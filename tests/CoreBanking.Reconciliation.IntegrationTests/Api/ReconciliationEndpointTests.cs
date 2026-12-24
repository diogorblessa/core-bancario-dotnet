using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

using CoreBanking.Ledger.Contracts.Events;
using CoreBanking.Reconciliation.Infrastructure.Messaging;
using CoreBanking.Reconciliation.IntegrationTests.Infrastructure;

using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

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

    // References outside Latin-1 must survive the database, or two different ones could be matched.
    [Fact]
    public async Task UnicodeReferences_AreKeptAndNotMatchedWithEachOther()
    {
        var ct = TestContext.Current.CancellationToken;
        var date = new DateOnly(2026, 4, 3);
        await ProcessDepositAsync("PIX-日本", 100m, date, ct);
        using var content = new MultipartFormDataContent
        {
            { new StringContent("2026-04-03"), "date" },
            { new ByteArrayContent(Encoding.UTF8.GetBytes("external_reference,date,amount\nPIX-中国,2026-04-03,100.00\n")), "file", "extrato.csv" },
        };
        var upload = await _api.CreateClient().PostAsync("/statements", content, ct);

        // A new item recomputes its reference group, reading both sides from the database. Stored as "PIX-??", the
        // query for "PIX-中国" would also return the "PIX-日本" item.
        await ProcessDepositAsync("PIX-中国", 100m, date, ct);
        var view = await ReadAsync(await _api.CreateClient().GetAsync("/reconciliations?date=2026-04-03", ct));

        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        var items = view.GetProperty("items").EnumerateArray()
            .Select(i => (i.GetProperty("externalReference").GetString(), i.GetProperty("status").GetString()))
            .ToList();
        Assert.Equal([("PIX-中国", "Matched"), ("PIX-日本", "MissingInStatement")], items);
    }

    // The Reconciler compares references exactly. The database must too: comparing them as equal, recomputing "PIX-1"
    // would also read "pix-1", and the two groups would collide on the key (date, reference, position 0).
    [Fact]
    public async Task ReferencesDifferingOnlyInCase_AreSeparateGroups()
    {
        var ct = TestContext.Current.CancellationToken;
        var date = new DateOnly(2026, 4, 4);
        using var content = new MultipartFormDataContent
        {
            { new StringContent("2026-04-04"), "date" },
            { new ByteArrayContent(Encoding.UTF8.GetBytes("external_reference,date,amount\nPIX-1,2026-04-04,10.00\npix-1,2026-04-04,10.00\n")), "file", "extrato.csv" },
        };
        var upload = await _api.CreateClient().PostAsync("/statements", content, ct);

        await ProcessDepositAsync("PIX-1", 10m, date, ct);
        var view = await ReadAsync(await _api.CreateClient().GetAsync("/reconciliations?date=2026-04-04", ct));

        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        var items = view.GetProperty("items").EnumerateArray()
            .Select(i => (i.GetProperty("externalReference").GetString(), i.GetProperty("status").GetString()))
            .ToList();
        Assert.Equal([("PIX-1", "Matched"), ("pix-1", "MissingInLedger")], items);
    }

    [Fact]
    public async Task Get_IsPaged_SummaryCountsTheWholeDate()
    {
        var ct = TestContext.Current.CancellationToken;
        using var content = new MultipartFormDataContent
        {
            { new StringContent("2026-04-05"), "date" },
            { new ByteArrayContent(Encoding.UTF8.GetBytes("external_reference,date,amount\nA,2026-04-05,1.00\nB,2026-04-05,2.00\nC,2026-04-05,3.00\n")), "file", "extrato.csv" },
        };
        await _api.CreateClient().PostAsync("/statements", content, ct);

        var page = await ReadAsync(await _api.CreateClient().GetAsync("/reconciliations?date=2026-04-05&page=2&pageSize=2", ct));
        var tooLarge = await _api.CreateClient().GetAsync("/reconciliations?date=2026-04-05&pageSize=201", ct);

        Assert.Equal(3, page.GetProperty("summary").GetProperty("MissingInLedger").GetInt32());
        Assert.Equal(3, page.GetProperty("totalItems").GetInt32());
        Assert.Equal(2, page.GetProperty("page").GetInt32());
        Assert.Equal(2, page.GetProperty("pageSize").GetInt32());
        Assert.Equal("C", Assert.Single(page.GetProperty("items").EnumerateArray()).GetProperty("externalReference").GetString());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, tooLarge.StatusCode);
        var problem = await tooLarge.Content.ReadFromJsonAsync<ProblemDetails>(ct);
        Assert.Equal("query.invalid_page_size", problem!.Extensions["code"]?.ToString());
    }

    // One upload with an item of each divergence and a matched one. The summary still counts the four.
    [Fact]
    public async Task Get_WithTwoStatuses_ReturnsOnlyThose()
    {
        var ct = TestContext.Current.CancellationToken;
        await SaveOneOfEachStatusAsync(new DateOnly(2026, 4, 6), ct);

        var view = await ReadAsync(await _api.CreateClient().GetAsync(
            "/reconciliations?date=2026-04-06&status=AmountMismatch&status=MissingInLedger", ct));

        Assert.Equal(
            [("B", "AmountMismatch"), ("C", "MissingInLedger")],
            view.GetProperty("items").EnumerateArray()
                .Select(i => (i.GetProperty("externalReference").GetString(), i.GetProperty("status").GetString())));
        Assert.Equal(2, view.GetProperty("totalItems").GetInt32());
        Assert.All(view.GetProperty("summary").EnumerateObject(), status => Assert.Equal(1, status.Value.GetInt32()));
    }

    // Enums also parse from numbers, so a number that is no status must be refused too.
    [Theory]
    [InlineData("Unknown")]
    [InlineData("99")]
    public async Task Get_WithUnknownStatus_Returns400(string status)
    {
        var ct = TestContext.Current.CancellationToken;
        await SaveOneOfEachStatusAsync(new DateOnly(2026, 4, 7), ct);

        var response = await _api.CreateClient().GetAsync($"/reconciliations?date=2026-04-07&status={status}", ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(ct);
        Assert.Equal("request.invalid", problem!.Extensions["code"]?.ToString());
    }

    // Date, reference and position identify an item: the screen puts them in its address.
    [Fact]
    public async Task Get_RepeatedReference_ItemsHaveDistinctPositions()
    {
        var ct = TestContext.Current.CancellationToken;
        await UploadAsync("2026-04-08", "R,2026-04-08,10.00\nR,2026-04-08,20.00\n", ct);

        var view = await ReadAsync(await _api.CreateClient().GetAsync("/reconciliations?date=2026-04-08", ct));

        Assert.Equal(
            [("R", 0), ("R", 1)],
            view.GetProperty("items").EnumerateArray()
                .Select(i => (i.GetProperty("externalReference").GetString(), i.GetProperty("position").GetInt32())));
    }

    [Fact]
    public async Task Get_ItemsCarryDifference()
    {
        var ct = TestContext.Current.CancellationToken;
        await SaveOneOfEachStatusAsync(new DateOnly(2026, 4, 9), ct);

        var view = await ReadAsync(await _api.CreateClient().GetAsync("/reconciliations?date=2026-04-09", ct));

        Assert.Equal(
            [("A", "0.00"), ("B", "1.00"), ("C", "50.00"), ("D", "-300.00")],
            view.GetProperty("items").EnumerateArray()
                .Select(i => (i.GetProperty("externalReference").GetString(), i.GetProperty("difference").GetRawText())));
    }

    // A matched, B with another amount, C only in the statement, D only in the ledger.
    private async Task SaveOneOfEachStatusAsync(DateOnly date, CancellationToken ct)
    {
        await ProcessDepositAsync("A", 10m, date, ct);
        await ProcessDepositAsync("B", 200m, date, ct);
        await ProcessDepositAsync("D", 300m, date, ct);
        await UploadAsync($"{date:yyyy-MM-dd}", $"A,{date:yyyy-MM-dd},10.00\nB,{date:yyyy-MM-dd},201.00\nC,{date:yyyy-MM-dd},50.00\n", ct);
    }

    private async Task UploadAsync(string date, string lines, CancellationToken ct)
    {
        using var content = new MultipartFormDataContent
        {
            { new StringContent(date), "date" },
            { new ByteArrayContent(Encoding.UTF8.GetBytes($"external_reference,date,amount\n{lines}")), "file", "extrato.csv" },
        };
        var response = await _api.CreateClient().PostAsync("/statements", content, ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task ProcessDepositAsync(string reference, decimal amount, DateOnly date, CancellationToken ct)
    {
        var posted = new JournalEntryPosted(
            Guid.NewGuid(),
            date,
            DateTimeOffset.UtcNow,
            reference,
            ReversalOf: null,
            [
                new PostedLine(Guid.NewGuid(), LedgerEvents.SettlementAccountCode, "Debit", amount),
                new PostedLine(Guid.NewGuid(), "4.1.1.000001", "Credit", amount),
            ]);
        await using var scope = fixture.Scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IJournalEntryPostedProcessor>().ProcessAsync(Guid.NewGuid(), posted, ct);
    }

    public void Dispose() => _api.Dispose();

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
}
