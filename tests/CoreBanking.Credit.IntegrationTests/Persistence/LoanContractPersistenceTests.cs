using CoreBanking.Credit.Application.Abstractions;
using CoreBanking.Credit.Domain.Loans;
using CoreBanking.Credit.IntegrationTests.Infrastructure;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CoreBanking.Credit.IntegrationTests.Persistence;

[Collection(CreditCollection.Name)]
public sealed class LoanContractPersistenceTests(CreditFixture fixture)
{
    private static readonly DateOnly GrantDate = new(2026, 3, 10);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Save_ThenLoad_RoundTripsContractAndInstallments()
    {
        var saved = NewContract();
        saved.RedateGrant(GrantDate.AddDays(1));
        saved.ConfirmGrant(GrantDate.AddDays(1));
        saved.StartPayment(1, 100.10m, GrantDate.AddDays(5));
        saved.ConfirmPayment(1, GrantDate.AddDays(6));
        saved.StartPayment(2, 200.20m, GrantDate.AddDays(7));
        await SaveAsync(saved);

        var loaded = await QueryAsync(r => r.GetAsync(saved.Id, Ct));

        // Assert.Equivalent compares every public property, including the installments.
        Assert.NotNull(loaded);
        Assert.NotSame(saved, loaded);
        Assert.Equivalent(saved, loaded, strict: true);
    }

    [Fact]
    public async Task Get_UnknownId_ReturnsNull() =>
        Assert.Null(await QueryAsync(r => r.GetAsync(Guid.NewGuid(), Ct)));

    [Fact]
    public async Task Save_Rejected_KeepsRejectionCode()
    {
        var rejected = NewContract();
        rejected.RejectGrant("entry.booking_date_in_closed_period");
        await SaveAsync(rejected);

        var loaded = await QueryAsync(r => r.GetAsync(rejected.Id, Ct));

        Assert.Equal("entry.booking_date_in_closed_period", loaded!.RejectionCode);
    }

    [Fact]
    public async Task ChangesToLoadedContract_AreSaved()
    {
        var contract = NewContract();
        await SaveAsync(contract);

        await using (var scope = fixture.CreateScope())
        {
            var tracked = await Repository(scope).GetAsync(contract.Id, Ct);
            tracked!.ConfirmGrant(GrantDate);
            tracked.StartPayment(1, 100.10m, GrantDate);
            await UnitOfWork(scope).SaveChangesAsync(Ct);
        }

        var loaded = await QueryAsync(r => r.GetAsync(contract.Id, Ct));
        Assert.Equal(LoanStatus.Active, loaded!.Status);
        Assert.Equal(InstallmentStatus.PendingPosting, loaded.Installments.Single(i => i.Number == 1).Status);
    }

    // The date is part of the ledger key, so if both were saved the customer would be debited twice.
    [Fact]
    public async Task ConcurrentPaymentsOfSameInstallment_OnlyFirstIsSaved()
    {
        var contract = Granted(GrantDate);
        await SaveAsync(contract);

        await AssertSecondSaveConflictsAsync(
            contract.Id,
            first => first.StartPayment(1, 100.10m, GrantDate.AddDays(1)),
            second => second.StartPayment(1, 100.10m, GrantDate.AddDays(2)));

        var loaded = await QueryAsync(r => r.GetAsync(contract.Id, Ct));
        Assert.Equal(GrantDate.AddDays(1), loaded!.Installments.Single(i => i.Number == 1).PaymentPostingDate);
    }

    [Fact]
    public async Task ConcurrentChangesToGrant_OnlyFirstIsSaved()
    {
        var contract = NewContract();
        await SaveAsync(contract);

        await AssertSecondSaveConflictsAsync(
            contract.Id,
            first => first.RedateGrant(GrantDate.AddDays(1)),
            second => second.RedateGrant(GrantDate.AddDays(2)));

        var loaded = await QueryAsync(r => r.GetAsync(contract.Id, Ct));
        Assert.Equal(GrantDate.AddDays(1), loaded!.GrantPostingDate);
    }

    [Fact]
    public async Task RequestKey_IsUniqueAndCaseSensitive()
    {
        var key = $"key-{Guid.NewGuid()}";
        var lower = NewContract(key: key);
        var upper = NewContract(key: key.ToUpperInvariant());
        await SaveAsync(lower);
        await SaveAsync(upper);

        Assert.Equal(lower.Id, (await QueryAsync(r => r.FindByRequestKeyAsync(key, Ct)))!.Id);
        Assert.Equal(upper.Id, (await QueryAsync(r => r.FindByRequestKeyAsync(key.ToUpperInvariant(), Ct)))!.Id);

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => SaveAsync(NewContract(key: key)));
        var sql = Assert.IsType<SqlException>(error.InnerException);
        Assert.Contains("'UX_LoanContracts_RequestKey'", sql.Message, StringComparison.Ordinal);
    }

    // The Idempotency-Key header accepts any character. In a varchar column both keys would become the same "?".
    [Fact]
    public async Task RequestKey_KeepsCharactersOutsideLatin1()
    {
        var suffix = Guid.NewGuid();
        var first = NewContract(key: $"日-{suffix}");
        await SaveAsync(first);

        Assert.Equal(first.Id, (await QueryAsync(r => r.FindByRequestKeyAsync($"日-{suffix}", Ct)))!.Id);
        Assert.Null(await QueryAsync(r => r.FindByRequestKeyAsync($"本-{suffix}", Ct)));
    }

    [Fact]
    public async Task GetWithPendingPostings_ReturnsPendingGrantAndPendingPayments()
    {
        var pendingGrant = NewContract();
        var pendingPayment = Granted(GrantDate);
        pendingPayment.StartPayment(1, 100.10m, GrantDate);
        var active = Granted(GrantDate);
        var rejected = NewContract();
        rejected.RejectGrant("account.closed");
        await SaveAsync(pendingGrant, pendingPayment, active, rejected);

        var found = (await QueryAsync(r => r.GetWithPendingPostingsAsync(Ct))).Select(c => c.Id).ToList();

        Assert.Contains(pendingGrant.Id, found);
        Assert.Contains(pendingPayment.Id, found);
        Assert.DoesNotContain(active.Id, found);
        Assert.DoesNotContain(rejected.Id, found);
    }

    // The GetOutstanding tests share the database, in any order. Each uses its own past year and settles its contracts
    // before the next test's asOf. This one has the latest year, so its contracts can stay open.
    [Fact]
    public async Task GetOutstanding_ExcludesGrantedAfterAsOfAndRejected()
    {
        var asOf = new DateOnly(2001, 1, 31);
        var grantedOnAsOf = Granted(asOf);
        var grantedAfter = Granted(asOf.AddDays(1));
        var pending = NewContract(asOf);
        var rejected = NewContract(asOf);
        rejected.RejectGrant("account.closed");
        await SaveAsync(grantedOnAsOf, grantedAfter, pending, rejected);

        var found = await QueryAsync(r => r.GetOutstandingAsync(asOf, 1, 50, Ct));

        var only = Assert.Single(found);
        Assert.Equal(grantedOnAsOf.Id, only.Id);
        Assert.Equal(300.30m, only.OutstandingAt(asOf));
    }

    // Filtered in the database, not after paging: a page with fewer items than pageSize must be the last one.
    [Fact]
    public async Task GetOutstanding_ExcludesSettledUpToAsOf_ButKeepsSettledLater()
    {
        var asOf = new DateOnly(2000, 6, 30);
        var settledOnAsOf = Settled(new DateOnly(2000, 6, 1), lastPaymentOn: asOf);
        var settledLater = Settled(new DateOnly(2000, 6, 2), lastPaymentOn: asOf.AddDays(1));
        await SaveAsync(settledOnAsOf, settledLater);

        var found = await QueryAsync(r => r.GetOutstandingAsync(asOf, 1, 50, Ct));

        var only = Assert.Single(found);
        Assert.Equal(settledLater.Id, only.Id);
        Assert.Equal(200.20m, only.OutstandingAt(asOf));
    }

    [Fact]
    public async Task GetOutstanding_PagesByGrantDate()
    {
        var asOf = new DateOnly(1999, 12, 31);
        var first = Settled(new DateOnly(1999, 1, 1), lastPaymentOn: asOf.AddDays(1));
        var second = Settled(new DateOnly(1999, 1, 2), lastPaymentOn: asOf.AddDays(1));
        var third = Settled(new DateOnly(1999, 1, 3), lastPaymentOn: asOf.AddDays(1));
        await SaveAsync(third, first, second);

        var page1 = await QueryAsync(r => r.GetOutstandingAsync(asOf, 1, 2, Ct));
        var page2 = await QueryAsync(r => r.GetOutstandingAsync(asOf, 2, 2, Ct));

        Assert.Equal([first.Id, second.Id], page1.Select(c => c.Id));
        Assert.Equal([third.Id], page2.Select(c => c.Id));
        Assert.All(page1, c => Assert.Equal(2, c.Installments.Count));
    }

    // The fixture's customer: GET /loans looks up every contract's customer in the ledger.
    private LoanContract NewContract(DateOnly? grantDate = null, string? key = null)
    {
        var date = grantDate ?? GrantDate;

        return LoanContract.Create(
            fixture.Customer.CustomerId,
            fixture.Customer.AccountCode,
            300.30m,
            date,
            [new ScheduledInstallment(date.AddMonths(1), 100.10m), new ScheduledInstallment(date.AddMonths(2), 200.20m)],
            key ?? Guid.NewGuid().ToString(),
            new string('a', 64));
    }

    private LoanContract Granted(DateOnly grantDate)
    {
        var contract = NewContract(grantDate);
        contract.ConfirmGrant(grantDate);

        return contract;
    }

    private LoanContract Settled(DateOnly grantDate, DateOnly lastPaymentOn)
    {
        var contract = Granted(grantDate);
        contract.StartPayment(1, 100.10m, grantDate);
        contract.ConfirmPayment(1, grantDate);
        contract.StartPayment(2, 200.20m, lastPaymentOn);
        contract.ConfirmPayment(2, lastPaymentOn);

        return contract;
    }

    private async Task SaveAsync(params LoanContract[] contracts)
    {
        await using var scope = fixture.CreateScope();

        foreach (var contract in contracts)
        {
            Repository(scope).Add(contract);
        }

        await UnitOfWork(scope).SaveChangesAsync(Ct);
    }

    // Both load the contract before either saves, like two requests at the same time.
    private async Task AssertSecondSaveConflictsAsync(Guid id, Action<LoanContract> first, Action<LoanContract> second)
    {
        await using var firstScope = fixture.CreateScope();
        await using var secondScope = fixture.CreateScope();
        first((await Repository(firstScope).GetAsync(id, Ct))!);
        second((await Repository(secondScope).GetAsync(id, Ct))!);

        await UnitOfWork(firstScope).SaveChangesAsync(Ct);
        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => UnitOfWork(secondScope).SaveChangesAsync(Ct));
    }

    // A new scope per query, so nothing comes from the DbContext that saved it.
    private async Task<T> QueryAsync<T>(Func<ILoanContractRepository, Task<T>> query)
    {
        await using var scope = fixture.CreateScope();

        return await query(Repository(scope));
    }

    private static ILoanContractRepository Repository(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<ILoanContractRepository>();

    private static IUnitOfWork UnitOfWork(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
}
