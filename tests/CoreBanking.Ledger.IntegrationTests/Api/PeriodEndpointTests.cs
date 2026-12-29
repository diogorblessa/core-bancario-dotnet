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

    // The last representable month: answered like any other, not with a 500. Its end date is only computed
    // once some period is closed, so the test closes one first.
    [Fact]
    public async Task Get_PeriodDecember9999_AfterAClose_Returns200Open()
    {
        var ct = TestContext.Current.CancellationToken;
        string period;

        await using (var scope = fixture.CreateScope())
        {
            period = (await scope.NextPeriodToCloseAsync(ct)).ToString();
        }

        (await _client.PostAsync($"/periods/{period}/close", null, ct)).EnsureSuccessStatusCode();

        var response = await _client.GetAsync("/periods/9999-12", ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            new AccountingPeriodView("9999-12", IsClosed: false),
            await response.Content.ReadFromJsonAsync<AccountingPeriodView>(ct));
    }

    [Fact]
    public async Task List_AsAnalyst_Returns200()
    {
        var ct = TestContext.Current.CancellationToken;
        string nextToClose;

        await using (var scope = fixture.CreateScope())
        {
            nextToClose = (await scope.NextPeriodToCloseAsync(ct)).ToString();
        }

        var response = await fixture.CreateApiClientAs("analyst").GetAsync("/periods", ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var calendar = await response.Content.ReadFromJsonAsync<AccountingCalendarView>(ct);
        Assert.Equal(nextToClose, calendar!.NextToClose);
        Assert.Equal("2026-01", calendar.Periods[^1].Period);
        Assert.Contains(new AccountingPeriodView(nextToClose, IsClosed: false), calendar.Periods);
    }
}
