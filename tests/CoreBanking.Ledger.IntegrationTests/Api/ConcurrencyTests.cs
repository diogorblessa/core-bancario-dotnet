using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using CoreBanking.Ledger.IntegrationTests.Infrastructure;

namespace CoreBanking.Ledger.IntegrationTests.Api;

// Real parallel HTTP requests against SQL Server: the database, not the test, decides who wins.
[Collection(SqlServerCollection.Name)]
public sealed class ConcurrencyTests(SqlServerFixture fixture)
{
    private readonly HttpClient _client = fixture.CreateApiClient();

    // Each withdrawal has its own key, so none is a replay: the row version of the account is what stops an overdraft.
    // Usually 10 succeed, but a request that loses the race 3 times gets 409 while there is still money, so the test
    // checks what is always true: every successful withdrawal left the account and the balance never went negative.
    [Fact]
    public async Task ParallelWithdrawals_NeverOverdraw()
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await _client.CreateCustomerAsync(ct);
        await _client.DepositAsync(customer.AccountId, 100m, ct);

        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ =>
            _client.PostAsJsonAsync(
                "/withdrawals", new { customer.AccountId, amount = 10m, externalReference = "EXT-CONCURRENCY" }, ct)));

        var succeeded = responses.Count(r => r.StatusCode == HttpStatusCode.Created);
        Assert.InRange(succeeded, 1, 10);
        Assert.Equal(Brl(100m - (10m * succeeded)), await BalanceAsync(customer.AccountId, ct));

        foreach (var failed in responses.Where(r => r.StatusCode != HttpStatusCode.Created))
        {
            if (failed.StatusCode == HttpStatusCode.Conflict)
            {
                await failed.AssertProblemAsync(409, "concurrency.conflict", ct);
            }
            else
            {
                await failed.AssertProblemAsync(422, "account.insufficient_balance", ct);
            }
        }
    }

    // Every deposit also posts to the settlement account. It stores no balance, so the deposits do not conflict there.
    [Fact]
    public async Task ParallelDepositsDifferentCustomers_AllSucceed()
    {
        var ct = TestContext.Current.CancellationToken;
        var customers = new List<Guid>();
        for (var i = 0; i < 20; i++)
        {
            customers.Add((await _client.CreateCustomerAsync(ct)).AccountId);
        }

        var responses = await Task.WhenAll(customers.Select(accountId => _client.PostDepositAsync(accountId, 10m, ct)));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        foreach (var accountId in customers)
        {
            Assert.Equal("10.00", await BalanceAsync(accountId, ct));
        }
    }

    // Balances come as JSON numbers with 2 decimal places, such as 0.00.
    private static string Brl(decimal amount) => amount.ToString("0.00", CultureInfo.InvariantCulture);

    private async Task<string> BalanceAsync(Guid accountId, CancellationToken ct)
    {
        using var json = JsonDocument.Parse(await _client.GetStringAsync($"/accounts/{accountId}/balance", ct));

        return json.RootElement.GetProperty("balance").GetRawText();
    }
}
