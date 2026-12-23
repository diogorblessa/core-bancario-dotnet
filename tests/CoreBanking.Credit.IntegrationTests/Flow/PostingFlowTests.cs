using CoreBanking.Credit.Application.Abstractions;
using CoreBanking.Credit.Application.Loans;
using CoreBanking.Credit.Domain;
using CoreBanking.Credit.Domain.Loans;
using CoreBanking.Credit.Infrastructure;
using CoreBanking.Credit.Infrastructure.Resending;
using CoreBanking.Credit.IntegrationTests.Infrastructure;
using CoreBanking.Ledger.Application.Customers;
using CoreBanking.Ledger.Contracts.Postings;
using CoreBanking.Ledger.Infrastructure.Persistence;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CoreBanking.Credit.IntegrationTests.Flow;

// Both modules for real, on the same database. Pending contracts left by other tests may be resent here too, so each
// test checks only its own contract.
[Collection(CreditCollection.Name)]
public sealed class PostingFlowTests(CreditFixture fixture)
{
    private static readonly DateOnly Today = CreditClock.Today(TimeProvider.System);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GrantAndPayment_PostToLedger()
    {
        var loan = await GrantAsync();
        var paid = await RunAsync<PayInstallmentHandler, LoanView>(
            h => h.HandleAsync(new PayInstallmentCommand(loan.Id, 1, 100.10m, null), Ct));

        Assert.Equal(LoanStatus.Active, paid.Status);
        Assert.Equal(InstallmentStatus.Paid, (await LoadAsync(loan.Id)).Installments.Single(i => i.Number == 1).Status);
        Assert.Equal(1, await CountEntriesAsync($"loan-{loan.Id}"));
        Assert.Equal(1, await CountEntriesAsync($"loan-{loan.Id}-1"));
    }

    [Fact]
    public async Task LedgerUnavailable_LeavesPendingThenResenderCompletes()
    {
        var loan = await GrantAsync(_ => throw new TimeoutException());

        Assert.Equal(LoanStatus.PendingGrant, (await LoadAsync(loan.Id)).Status);
        Assert.Equal(0, await CountEntriesAsync($"loan-{loan.Id}"));

        await RunAsync<ResendPendingPostingsHandler, int>(h => h.HandleAsync(Ct));

        var completed = await LoadAsync(loan.Id);
        Assert.Equal(LoanStatus.Active, completed.Status);
        Assert.Equal(Today, completed.GrantDate);
        Assert.Equal(1, await CountEntriesAsync($"loan-{loan.Id}"));
    }

    // The ledger commits, but the answer never arrives. The credit module cannot tell this from the case above.
    [Fact]
    public async Task Resend_AfterLostResponse_DoesNotDuplicateEntry()
    {
        var loan = await GrantAsync(async post =>
        {
            await post();
            throw new TimeoutException();
        });
        Assert.Equal(LoanStatus.PendingGrant, (await LoadAsync(loan.Id)).Status);
        Assert.Equal(1, await CountEntriesAsync($"loan-{loan.Id}"));

        var results = new List<LedgerPostingResult>();
        await RunAsync<ResendPendingPostingsHandler, int>(h => h.HandleAsync(Ct), async post =>
        {
            var result = await post();
            results.Add(result);

            return result;
        });

        Assert.Contains(results, r => r.Replayed);
        Assert.Equal(LoanStatus.Active, (await LoadAsync(loan.Id)).Status);
        Assert.Equal(1, await CountEntriesAsync($"loan-{loan.Id}"));
    }

    // Without the lock, the resender could be refused and reopen the installment while the request is accepted. The
    // customer would then be debited for an installment that is still open.
    [Fact]
    public async Task Resend_WhileRequestIsRunning_WaitsForItsOutcome()
    {
        var loan = await GrantAsync();
        var insideLedgerCall = new TaskCompletionSource();
        var release = new TaskCompletionSource();

        var payment = RunAsync<PayInstallmentHandler, LoanView>(
            h => h.HandleAsync(new PayInstallmentCommand(loan.Id, 1, 100.10m, null), Ct),
            async post =>
            {
                insideLedgerCall.SetResult();
                await release.Task;

                return await post();
            });
        await insideLedgerCall.Task;

        var resend = RunAsync<ResendPendingPostingsHandler, int>(
            h => h.HandleAsync(Ct),
            _ => throw new LedgerRejectedException("account.insufficient_balance", "Refused."));
        await Task.WhenAny(resend, Task.Delay(TimeSpan.FromSeconds(1), Ct));
        var finishedEarly = resend.IsCompleted;
        release.SetResult();
        await payment;
        await resend;

        Assert.False(finishedEarly);
        Assert.Equal(InstallmentStatus.Paid, (await LoadAsync(loan.Id)).Installments.Single(i => i.Number == 1).Status);
        Assert.Equal(1, await CountEntriesAsync($"loan-{loan.Id}-1"));
    }

    [Fact]
    public async Task ConcurrentGrantsWithSameKey_CreateOneContract()
    {
        var command = await NewGrantCommandAsync();

        var views = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ =>
            RunAsync<GrantLoanHandler, LoanView>(h => h.HandleAsync(command, Ct))));

        var id = Assert.Single(views.Select(v => v.Id).Distinct());
        Assert.All(views, v => Assert.Equal(LoanStatus.Active, v.Status));
        Assert.Equal(1, await CountEntriesAsync($"loan-{id}"));
    }

    [Fact]
    public async Task Resender_CompletesPending_EvenAfterFailedCycle()
    {
        var loan = await GrantAsync(_ => throw new TimeoutException());
        await using var scope = fixture.CreateScope();
        var scopes = new FirstScopeFails(scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>());
        using var resender = new PendingPostingsResender(
            scopes,
            Options.Create(new CreditOptions { ResendInterval = TimeSpan.FromMilliseconds(100) }),
            TimeProvider.System,
            NullLogger<PendingPostingsResender>.Instance);

        await resender.StartAsync(Ct);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        while ((await LoadAsync(loan.Id)).Status == LoanStatus.PendingGrant)
        {
            await Task.Delay(100, timeout.Token);
        }

        await resender.StopAsync(Ct);

        Assert.True(scopes.Failed);
        Assert.Equal(LoanStatus.Active, (await LoadAsync(loan.Id)).Status);
    }

    private async Task<LoanView> GrantAsync(
        Func<Func<Task<LedgerPostingResult>>, Task<LedgerPostingResult>>? intercept = null)
    {
        var command = await NewGrantCommandAsync();

        return await RunAsync<GrantLoanHandler, LoanView>(h => h.HandleAsync(command, Ct), intercept);
    }

    private async Task<GrantLoanCommand> NewGrantCommandAsync()
    {
        var customer = await RunAsync<CreateCustomerHandler, CustomerCreated>(
            h => h.HandleAsync(new CreateCustomerCommand("Ana", TestCpf.Next()), Ct));

        return new GrantLoanCommand(
            Guid.NewGuid().ToString(),
            new string('a', 64),
            customer.CustomerId,
            300.30m,
            null,
            [new ScheduledInstallment(Today.AddMonths(1), 100.10m), new ScheduledInstallment(Today.AddMonths(2), 200.20m)]);
    }

    // A new scope per call, like one HTTP request.
    private async Task<TResult> RunAsync<THandler, TResult>(
        Func<THandler, Task<TResult>> run,
        Func<Func<Task<LedgerPostingResult>>, Task<LedgerPostingResult>>? intercept = null)
        where THandler : notnull
    {
        await using var scope = fixture.CreateScope();
        var services = scope.ServiceProvider;
        var handler = intercept is null
            ? services.GetRequiredService<THandler>()
            : ActivatorUtilities.CreateInstance<THandler>(
                services, new InterceptedLedger(services.GetRequiredService<ILedgerPostingService>(), intercept));

        return await run(handler);
    }

    private async Task<LoanContract> LoadAsync(Guid id)
    {
        await using var scope = fixture.CreateScope();

        return (await scope.ServiceProvider.GetRequiredService<ILoanContractRepository>().GetAsync(id, Ct))!;
    }

    private async Task<int> CountEntriesAsync(string externalReference)
    {
        await using var scope = fixture.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<LedgerDbContext>()
            .JournalEntries.CountAsync(e => e.ExternalReference == externalReference, Ct);
    }

    private sealed class FirstScopeFails(IServiceScopeFactory inner) : IServiceScopeFactory
    {
        public bool Failed { get; private set; }

        public IServiceScope CreateScope()
        {
            if (!Failed)
            {
                Failed = true;
                throw new InvalidOperationException("Database unavailable.");
            }

            return inner.CreateScope();
        }
    }
}
