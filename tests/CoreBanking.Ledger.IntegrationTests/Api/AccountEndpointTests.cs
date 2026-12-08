using System.Net;
using System.Text.Json;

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
        var line = Assert.Single(json.RootElement.EnumerateArray());
        Assert.Equal(deposit.JournalEntryId, line.GetProperty("journalEntryId").GetGuid());
        Assert.Equal("Credit", line.GetProperty("side").GetString());
        Assert.Equal("100.00", line.GetProperty("amount").GetRawText());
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
}
