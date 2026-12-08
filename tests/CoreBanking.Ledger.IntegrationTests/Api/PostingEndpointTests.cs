using System.Net;
using System.Net.Http.Json;

using CoreBanking.Ledger.Application.Postings;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;

using Microsoft.EntityFrameworkCore;

namespace CoreBanking.Ledger.IntegrationTests.Api;

[Collection(SqlServerCollection.Name)]
public sealed class PostingEndpointTests(SqlServerFixture fixture)
{
    private readonly HttpClient _client = fixture.CreateApiClient();

    [Fact]
    public async Task Post_Deposit_Returns201WithEntryId()
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await _client.CreateCustomerAsync(ct);

        var response = await _client.PostDepositAsync(customer.AccountId, 100m, ct);

        await AssertPostedAsync(response, ct);
    }

    [Fact]
    public async Task Post_Withdrawal_Returns201WithEntryId()
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await _client.CreateCustomerAsync(ct);
        await _client.DepositAsync(customer.AccountId, 100m, ct);

        var response = await _client.PostAsJsonAsync(
            "/withdrawals", new { accountId = customer.AccountId, amount = 40m, externalReference = "EXT-API" }, ct);

        await AssertPostedAsync(response, ct);
    }

    [Fact]
    public async Task Withdrawal_InsufficientBalance_Returns422WithCode()
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await _client.CreateCustomerAsync(ct);

        var response = await _client.PostAsJsonAsync(
            "/withdrawals", new { accountId = customer.AccountId, amount = 10m, externalReference = "EXT-API" }, ct);

        await response.AssertProblemAsync(422, "account.insufficient_balance", ct);
    }

    [Fact]
    public async Task Post_Transfer_Returns201WithEntryId()
    {
        var ct = TestContext.Current.CancellationToken;
        var from = await _client.CreateCustomerAsync(ct);
        var to = await _client.CreateCustomerAsync(ct);
        await _client.DepositAsync(from.AccountId, 100m, ct);

        var response = await _client.PostAsJsonAsync(
            "/transfers", new { fromAccountId = from.AccountId, toAccountId = to.AccountId, amount = 25m }, ct);

        await AssertPostedAsync(response, ct);
    }

    [Fact]
    public async Task Post_Reversal_Returns201WithNewEntryId()
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await _client.CreateCustomerAsync(ct);
        var deposit = await _client.DepositAsync(customer.AccountId, 100m, ct);

        var response = await _client.PostAsync($"/journal-entries/{deposit.JournalEntryId}/reversal", null, ct);

        var reversal = await AssertPostedAsync(response, ct);
        Assert.NotEqual(deposit.JournalEntryId, reversal.JournalEntryId);
    }

    private static async Task<PostingResult> AssertPostedAsync(HttpResponseMessage response, CancellationToken ct)
    {
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var posted = await response.Content.ReadFromJsonAsync<PostingResult>(ct);
        Assert.NotEqual(Guid.Empty, posted!.JournalEntryId);

        return posted;
    }

    [Fact]
    public async Task Post_DepositAboveMaxStored_Returns422WithCode()
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await _client.CreateCustomerAsync(ct);

        var response = await _client.PostDepositAsync(customer.AccountId, 100_000_000_000_000_000m, ct);

        await response.AssertProblemAsync(422, "money.out_of_range", ct);
    }

    [Fact]
    public async Task Post_DepositBeforeCalendarStart_Returns422WithCode()
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await _client.CreateCustomerAsync(ct);

        var response = await _client.PostAsJsonAsync(
            "/deposits",
            new { accountId = customer.AccountId, amount = 10m, bookingDate = "0001-01-01", externalReference = "EXT-API" },
            ct);

        await response.AssertProblemAsync(422, "entry.booking_date_before_calendar_start", ct);
    }

    // A refused transfer changes nothing: neither account moves and no event is written.
    [Fact]
    public async Task Post_TransferRefused_LeavesBothAccountsAndOutboxUnchanged()
    {
        var ct = TestContext.Current.CancellationToken;
        var from = await _client.CreateCustomerAsync(ct);
        var to = await _client.CreateCustomerAsync(ct);
        await _client.DepositAsync(from.AccountId, 10m, ct);
        var eventsBefore = await EventsMentioningAsync(from.AccountId, ct);

        var response = await _client.PostAsJsonAsync(
            "/transfers", new { fromAccountId = from.AccountId, toAccountId = to.AccountId, amount = 25m }, ct);

        await response.AssertProblemAsync(422, "account.insufficient_balance", ct);
        await using var scope = fixture.CreateScope();
        Assert.Equal(10m, (await scope.Accounts.GetByIdAsync(from.AccountId, ct))!.CurrentBalance.Amount);
        Assert.True((await scope.Accounts.GetByIdAsync(to.AccountId, ct))!.CurrentBalance.IsZero);
        Assert.Equal(eventsBefore, await EventsMentioningAsync(from.AccountId, ct));
        Assert.Equal(0, await EventsMentioningAsync(to.AccountId, ct));
    }

    private async Task<int> EventsMentioningAsync(Guid accountId, CancellationToken ct)
    {
        await using var scope = fixture.CreateScope();

        return await scope.Db.OutboxMessages.CountAsync(m => m.Payload.Contains(accountId.ToString()), ct);
    }
}
