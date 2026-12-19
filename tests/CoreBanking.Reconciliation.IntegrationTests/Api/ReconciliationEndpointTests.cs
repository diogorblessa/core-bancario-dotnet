using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

using CoreBanking.Reconciliation.IntegrationTests.Infrastructure;

using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;

namespace CoreBanking.Reconciliation.IntegrationTests.Api;

// Each test uses its own date, because the statements of every test share one database.
[Collection(ReconciliationCollection.Name)]
public sealed class ReconciliationEndpointTests(ReconciliationFixture fixture) : IDisposable
{
    private readonly ReconciliationServiceFactory _api = new(fixture.Configuration.GetConnectionString("Reconciliation")!);

    [Fact]
    public async Task GetUnknownDate_Returns404()
    {
        var response = await _api.CreateClient()
            .GetAsync("/reconciliations?date=2026-04-01", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestContext.Current.CancellationToken);
        Assert.Equal("statement.not_found", problem!.Extensions["code"]?.ToString());
    }

    [Fact]
    public async Task Upload_ReturnsReconciliationOfTheDate()
    {
        var ct = TestContext.Current.CancellationToken;
        using var content = new MultipartFormDataContent
        {
            { new StringContent("2026-04-02"), "date" },
            { new ByteArrayContent(Encoding.UTF8.GetBytes("external_reference,date,amount\nX-1,2026-04-02,10.00\n")), "file", "extrato.csv" },
        };

        var upload = await _api.CreateClient().PostAsync("/statements", content, ct);
        var get = await _api.CreateClient().GetAsync("/reconciliations?date=2026-04-02", ct);

        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        foreach (var view in new[] { await ReadAsync(upload), await ReadAsync(get) })
        {
            Assert.Equal("2026-04-02", view.GetProperty("date").GetString());
            var summary = view.GetProperty("summary");
            Assert.Equal(1, summary.GetProperty("MissingInLedger").GetInt32());
            Assert.Equal(0, summary.GetProperty("Matched").GetInt32());
            Assert.Equal(0, summary.GetProperty("AmountMismatch").GetInt32());
            Assert.Equal(0, summary.GetProperty("MissingInStatement").GetInt32());

            var item = Assert.Single(view.GetProperty("items").EnumerateArray());
            Assert.Equal("X-1", item.GetProperty("externalReference").GetString());
            Assert.Equal("MissingInLedger", item.GetProperty("status").GetString());
            Assert.Equal("10.00", item.GetProperty("statementAmount").GetRawText());
        }
    }

    public void Dispose() => _api.Dispose();

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
}
