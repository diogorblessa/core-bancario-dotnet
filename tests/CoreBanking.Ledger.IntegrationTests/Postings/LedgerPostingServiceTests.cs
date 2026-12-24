using System.Net.Http.Json;

using CoreBanking.Ledger.Contracts.Accounts;
using CoreBanking.Ledger.Contracts.Postings;
using CoreBanking.Ledger.Domain;
using CoreBanking.Ledger.Domain.Accounts;
using CoreBanking.Ledger.IntegrationTests.Api;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CoreBanking.Ledger.IntegrationTests.Postings;

// Called as another module would: only through Ledger.Contracts, with account codes.
[Collection(SqlServerCollection.Name)]
public sealed class LedgerPostingServiceTests(SqlServerFixture fixture)
{
    private static readonly DateOnly Today = LedgerClock.Today(TimeProvider.System);

    private readonly ILedgerPostingService _service = fixture.ApiServices.GetRequiredService<ILedgerPostingService>();

    [Fact]
    public async Task SameIdempotencyKey_PostsOnce()
    {
        var ct = TestContext.Current.CancellationToken;
        var request = Grant(await CreateCustomerAccountCodeAsync(ct), 100m);
        var key = NewKey();

        var first = await _service.PostAsync(request, key, ct);
        var second = await _service.PostAsync(request, key, ct);

        Assert.False(first.Replayed);
        Assert.Equal(new LedgerPostingResult(first.JournalEntryId, Replayed: true), second);

        await using var scope = fixture.CreateScope();
        var entry = await scope.Db.JournalEntries.SingleAsync(e => e.ExternalReference == request.ExternalReference, ct);
        Assert.Equal(first.JournalEntryId, entry.Id);
        Assert.Equal(request.BookingDate, entry.BookingDate);

        var loans = await scope.Accounts.GetByCodeAsync(LedgerAccountCodes.LoansReceivable, ct);
        var customer = await scope.Accounts.GetByCodeAsync(request.Lines[1].AccountCode, ct);
        var saved = (await scope.Entries.GetByIdAsync(entry.Id, ct))!;
        Assert.Equal(PostingSide.Debit, Assert.Single(saved.Postings, p => p.AccountId == loans.Id).Side);
        Assert.Equal(PostingSide.Credit, Assert.Single(saved.Postings, p => p.AccountId == customer.Id).Side);
        Assert.Equal(100m, customer.CurrentBalance.Amount);
    }

    // A resend reads the amount back from a decimal(19,2) column, so 100 becomes 100.00: still the same request.
    [Fact]
    public async Task SameKeySameAmountWithOtherScale_Replays()
    {
        var ct = TestContext.Current.CancellationToken;
        var request = Grant(await CreateCustomerAccountCodeAsync(ct), 100m);
        var key = NewKey();

        var first = await _service.PostAsync(request, key, ct);
        var second = await _service.PostAsync(
            request with { Lines = [.. request.Lines.Select(l => l with { Amount = 100.00m })] }, key, ct);

        Assert.Equal(new LedgerPostingResult(first.JournalEntryId, Replayed: true), second);
    }

    // The key was already posted, so this is not a refusal: a caller that undid its side on a LedgerRejectedException
    // would undo an operation the ledger keeps. A technical failure leaves it pending, for someone to look at.
    [Fact]
    public async Task SameKeyDifferentRequest_ThrowsTechnicalFailureNotRejection()
    {
        var ct = TestContext.Current.CancellationToken;
        var accountCode = await CreateCustomerAccountCodeAsync(ct);
        var request = Grant(accountCode, 100m);
        var key = NewKey();
        await _service.PostAsync(request, key, ct);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.PostAsync(Grant(accountCode, 200m), key, ct));

        Assert.Contains("idempotency.key_reuse_mismatch", error.Message, StringComparison.Ordinal);
    }

    // An HTTP client could guess a module's key and use it first. The module's posting must still go through.
    [Fact]
    public async Task KeyAlreadyUsedOverHttp_DoesNotBlockThePosting()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = fixture.CreateApiClient();
        var customer = await client.CreateCustomerAsync(ct);
        var key = NewKey();
        using var deposit = new HttpRequestMessage(HttpMethod.Post, "/deposits");
        deposit.Content = JsonContent.Create(
            new { accountId = customer.AccountId, amount = 10m, externalReference = "EXT-MODULE-KEY" });
        deposit.Headers.Add("Idempotency-Key", key);
        (await client.SendAsync(deposit, ct)).EnsureSuccessStatusCode();

        var result = await _service.PostAsync(Grant(customer.AccountCode, 100m), key, ct);

        Assert.False(result.Replayed);
        await using var scope = fixture.CreateScope();
        Assert.Equal(110m, (await scope.Accounts.GetByCodeAsync(customer.AccountCode, ct)).CurrentBalance.Amount);
        Assert.NotNull(await scope.Idempotency.FindAsync($"module:{key}", ct));
    }

    [Fact]
    public async Task UnbalancedRequest_ThrowsRejected()
    {
        var ct = TestContext.Current.CancellationToken;
        var request = Grant(await CreateCustomerAccountCodeAsync(ct), 100m);

        await AssertRejectedAsync(
            "entry.unbalanced",
            request with { Lines = [request.Lines[0], request.Lines[1] with { Amount = 99m }] },
            NewKey(),
            ct);
    }

    [Fact]
    public async Task UnknownAccountCode_ThrowsRejected()
    {
        var ct = TestContext.Current.CancellationToken;

        await AssertRejectedAsync("account.not_found", Grant("9.9.9", 100m), NewKey(), ct);
    }

    [Fact]
    public async Task ClosedPeriod_ThrowsRejected()
    {
        var ct = TestContext.Current.CancellationToken;
        var accountCode = await CreateCustomerAccountCodeAsync(ct);
        DateOnly closedDate;

        await using (var scope = fixture.CreateScope())
        {
            var period = await scope.NextPeriodToCloseAsync(ct);
            (await scope.Calendars.GetAsync(ct)).Close(period, Today);
            await scope.UnitOfWork.SaveChangesAsync(ct);
            closedDate = period.EndDate;
        }

        await AssertRejectedAsync(
            "entry.booking_date_in_closed_period",
            Grant(accountCode, 100m) with { BookingDate = closedDate },
            NewKey(),
            ct);
    }

    [Fact]
    public async Task LoansReceivableAccount_IsSeeded()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var scope = fixture.CreateScope();

        var account = await scope.Accounts.FindByCodeAsync(LedgerAccountCodes.LoansReceivable, ct);

        Assert.NotNull(account);
        Assert.Equal(AccountNature.Asset, account.Nature);
        Assert.Equal(AccountType.Internal, account.Type);
    }

    private async Task AssertRejectedAsync(string code, LedgerPostingRequest request, string key, CancellationToken ct)
    {
        var error = await Assert.ThrowsAsync<LedgerRejectedException>(() => _service.PostAsync(request, key, ct));

        Assert.Equal(code, error.Code);
    }

    private async Task<string> CreateCustomerAccountCodeAsync(CancellationToken ct)
    {
        await using var scope = fixture.CreateScope();

        return (await scope.CreateCustomerAsync(ct)).AccountCode;
    }

    // A loan grant: the bank's receivable goes up and the customer gets the money.
    private static LedgerPostingRequest Grant(string customerAccountCode, decimal amount) => new(
        Today,
        "Concessão de empréstimo",
        $"loan-{Guid.NewGuid()}",
        [
            new LedgerPostingLine(LedgerAccountCodes.LoansReceivable, LedgerPostingSide.Debit, amount),
            new LedgerPostingLine(customerAccountCode, LedgerPostingSide.Credit, amount),
        ]);

    private static string NewKey() => $"loan-grant:{Guid.NewGuid()}:{Today:yyyy-MM-dd}";
}
