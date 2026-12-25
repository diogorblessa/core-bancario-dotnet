using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using CoreBanking.Ledger.Application.Postings;
using CoreBanking.Ledger.Domain;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;

namespace CoreBanking.Ledger.IntegrationTests.Api;

[Collection(SqlServerCollection.Name)]
public sealed class AccountEndpointTests(SqlServerFixture fixture)
{
    private readonly HttpClient _client = fixture.CreateApiClient();

    [Fact]
    public async Task Post_CloseAccount_WithZeroBalance_Returns204()
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await _client.CreateCustomerAsync(ct);

        var response = await _client.PostAsync($"/accounts/{customer.AccountId}/close", null, ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    // A new account has no postings, so its balance is 0m (no decimal places) until the API formats it.
    [Fact]
    public async Task Get_Balance_ReturnsAmountWithTwoDecimals()
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await _client.CreateCustomerAsync(ct);

        var response = await _client.GetAsync($"/accounts/{customer.AccountId}/balance", ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("\"balance\":0.00", await response.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Balance_UnknownAccount_Returns404()
    {
        var ct = TestContext.Current.CancellationToken;

        var response = await _client.GetAsync($"/accounts/{Guid.NewGuid()}/balance", ct);

        await response.AssertProblemAsync(404, "account.not_found", ct);
    }

    [Fact]
    public async Task Get_Entries_ReturnsStatementLines()
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await _client.CreateCustomerAsync(ct);
        var deposit = await _client.DepositAsync(customer.AccountId, 100m, ct);

        var response = await _client.GetAsync($"/accounts/{customer.AccountId}/entries?page=1&pageSize=10", ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        Assert.Equal(1, json.RootElement.GetProperty("totalItems").GetInt32());
        var line = Assert.Single(json.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(deposit.JournalEntryId, line.GetProperty("journalEntryId").GetGuid());
        Assert.Equal("Credit", line.GetProperty("side").GetString());
        Assert.Equal("100.00", line.GetProperty("amount").GetRawText());
    }

    [Fact]
    public async Task Get_EntriesAsOfDayBefore_ReturnsNone()
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await _client.CreateCustomerAsync(ct);
        await _client.DepositAsync(customer.AccountId, 100m, ct);

        // Two days back, so the deposit is later in any time zone.
        var asOf = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-2);
        var body = await _client.GetStringAsync($"/accounts/{customer.AccountId}/entries?asOf={asOf:yyyy-MM-dd}", ct);

        Assert.Equal("""{"totalItems":0,"items":[]}""", body);
    }

    [Fact]
    public async Task Get_EntriesWithPageBeyondIntRange_Returns422WithCode()
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await _client.CreateCustomerAsync(ct);

        var response = await _client.GetAsync(
            $"/accounts/{customer.AccountId}/entries?page={int.MaxValue}&pageSize=200", ct);

        await response.AssertProblemAsync(422, "query.invalid_page", ct);
    }

    // The settlement account is shared by every test in the database, so the test reads all pages of the day
    // and looks only for its own entries.
    [Fact]
    public async Task GetEntriesByCodeAndDate_ReturnsSettlementLinesOfThatDate()
    {
        var ct = TestContext.Current.CancellationToken;
        var today = LedgerClock.Today(TimeProvider.System);
        var reference = $"EXT-DAY-{Guid.NewGuid():N}";
        var customer = await _client.CreateCustomerAsync(ct);
        var deposit = await PostAsync("/deposits", customer.AccountId, 100m, today, reference, ct);
        var withdrawal = await PostAsync("/withdrawals", customer.AccountId, 30m, today, reference, ct);

        var todayLines = await GetDayEntriesAsync(today, ct);
        var yesterdayLines = await GetDayEntriesAsync(today.AddDays(-1), ct);

        var depositLine = Assert.Single(todayLines, l => l.GetProperty("journalEntryId").GetGuid() == deposit);
        Assert.Equal(reference, depositLine.GetProperty("externalReference").GetString());
        Assert.Equal(today.ToString("yyyy-MM-dd"), depositLine.GetProperty("bookingDate").GetString());
        Assert.Equal("Debit", depositLine.GetProperty("side").GetString());
        Assert.Equal("100.00", depositLine.GetProperty("amount").GetRawText());

        var withdrawalLine = Assert.Single(todayLines, l => l.GetProperty("journalEntryId").GetGuid() == withdrawal);
        Assert.Equal(reference, withdrawalLine.GetProperty("externalReference").GetString());
        Assert.Equal("Credit", withdrawalLine.GetProperty("side").GetString());
        Assert.Equal("30.00", withdrawalLine.GetProperty("amount").GetRawText());

        Assert.DoesNotContain(yesterdayLines, l => l.GetProperty("journalEntryId").GetGuid() == deposit);
    }

    [Fact]
    public async Task GetEntriesByCode_UnknownCode_Returns404()
    {
        var ct = TestContext.Current.CancellationToken;

        var response = await _client.GetAsync("/accounts/by-code/9.9.9/entries?date=2026-11-24", ct);

        await response.AssertProblemAsync(404, "account.not_found", ct);
    }

    [Fact]
    public async Task GetEntriesByCode_WithoutDate_Returns400()
    {
        var ct = TestContext.Current.CancellationToken;

        var response = await _client.GetAsync("/accounts/by-code/1.1.2/entries", ct);

        await response.AssertProblemAsync(400, "request.invalid", ct);
    }

    [Fact]
    public async Task GetBalanceByCode_LoansReceivable_Returns200()
    {
        var ct = TestContext.Current.CancellationToken;

        var response = await _client.GetAsync("/accounts/by-code/1.6.1/balance?asOf=2026-01-31", ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        Assert.Equal("1.6.1", json.RootElement.GetProperty("accountCode").GetString());
        Assert.Equal("2026-01-31", json.RootElement.GetProperty("asOf").GetString());
        Assert.Equal("0.00", json.RootElement.GetProperty("balance").GetRawText());
    }

    [Fact]
    public async Task GetBalanceByCode_CustomerAccount_Returns404()
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await _client.CreateCustomerAsync(ct);

        var response = await _client.GetAsync($"/accounts/by-code/{customer.AccountCode}/balance", ct);

        await response.AssertProblemAsync(404, "account.not_found", ct);
    }

    private async Task<Guid> PostAsync(
        string route, Guid accountId, decimal amount, DateOnly bookingDate, string externalReference, CancellationToken ct)
    {
        var response = await _client.PostAsJsonAsync(route, new { accountId, amount, bookingDate, externalReference }, ct);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<PostingResult>(ct))!.JournalEntryId;
    }

    private async Task<List<JsonElement>> GetDayEntriesAsync(DateOnly date, CancellationToken ct)
    {
        var lines = new List<JsonElement>();
        for (var page = 1; ; page++)
        {
            var response = await _client.GetAsync(
                $"/accounts/by-code/1.1.2/entries?date={date:yyyy-MM-dd}&page={page}&pageSize=200", ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var pageLines = json.RootElement.EnumerateArray().Select(l => l.Clone()).ToList();
            lines.AddRange(pageLines);

            if (pageLines.Count < 200)
            {
                return lines;
            }
        }
    }
}
