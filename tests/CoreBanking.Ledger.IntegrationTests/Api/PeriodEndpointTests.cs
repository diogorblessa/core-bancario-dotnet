using System.Net;
using System.Net.Http.Json;

using CoreBanking.Ledger.Application.Periods;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;

namespace CoreBanking.Ledger.IntegrationTests.Api;

[Collection(SqlServerCollection.Name)]
public sealed class PeriodEndpointTests(SqlServerFixture fixture)
{
    private readonly HttpClient _client = fixture.CreateApiClient();

    [Fact]
    public async Task Post_ClosePeriod_Returns200WithClosedPeriod()
    {
        var ct = TestContext.Current.CancellationToken;
        string period;

        await using (var scope = fixture.CreateScope())
        {
            period = (await scope.NextPeriodToCloseAsync(ct)).ToString();
        }

        var response = await _client.PostAsync($"/periods/{period}/close", null, ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            new AccountingPeriodView(period, IsClosed: true),
            await response.Content.ReadFromJsonAsync<AccountingPeriodView>(ct));
    }

    [Fact]
    public async Task Get_Period_Returns200WithStatus()
    {
        var ct = TestContext.Current.CancellationToken;

        var response = await _client.GetAsync("/periods/2999-12", ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            new AccountingPeriodView("2999-12", IsClosed: false),
            await response.Content.ReadFromJsonAsync<AccountingPeriodView>(ct));
    }
}
