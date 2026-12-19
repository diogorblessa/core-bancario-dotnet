using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

using CoreBanking.Ledger.Contracts.Events;
using CoreBanking.Reconciliation.Infrastructure.Messaging;
using CoreBanking.Reconciliation.IntegrationTests.Api;
using CoreBanking.Reconciliation.IntegrationTests.Infrastructure;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CoreBanking.Reconciliation.IntegrationTests.Concurrency;

// A statement upload and a new ledger item of the same date, at the same time. Without the lock of the date, each
// run can read the database before the other one commits, and the item never shows up in the results.
[Collection(ReconciliationCollection.Name)]
public sealed class ReconciliationConcurrencyTests(ReconciliationFixture fixture) : IDisposable
{
    private readonly ReconciliationServiceFactory _api = new(fixture.Configuration.GetConnectionString("Reconciliation")!);

    [Fact]
    public async Task UploadAndNewItemSameDate_ResultIncludesItem()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = _api.CreateClient();

        // A race does not happen on every run, so the test repeats it, each time on a new date.
        for (var i = 0; i < 20; i++)
        {
            var date = new DateOnly(2026, 5, 1).AddDays(i);
            var day = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var posted = Deposit(date);

            await Task.WhenAll(UploadAsync(client, day, ct), ProcessAsync(posted, ct));

            var view = await client.GetFromJsonAsync<JsonElement>($"/reconciliations?date={day}", ct);
            var journalEntryIds = view.GetProperty("items").EnumerateArray()
                .Where(item => item.GetProperty("journalEntryId").ValueKind == JsonValueKind.String)
                .Select(item => item.GetProperty("journalEntryId").GetGuid());
            Assert.Contains(posted.JournalEntryId, journalEntryIds);
        }
    }

    // Two uploads of one date: without the lock both delete nothing, both insert, and the second fails on the
    // statement's primary key. With it, the second waits, then replaces the first.
    [Fact]
    public async Task ConcurrentUploadsSameDate_BothSucceed()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = _api.CreateClient();

        for (var i = 0; i < 20; i++)
        {
            var day = new DateOnly(2026, 6, 1).AddDays(i).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            var responses = await Task.WhenAll(
                PostStatementAsync(client, day, $"A-1,{day},10.00\nA-2,{day},20.00\n", ct),
                PostStatementAsync(client, day, $"B-1,{day},30.00\n", ct));

            Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));

            // One whole statement is left, never lines of both.
            var view = await client.GetFromJsonAsync<JsonElement>($"/reconciliations?date={day}", ct);
            var references = view.GetProperty("items").EnumerateArray()
                .Select(item => item.GetProperty("externalReference").GetString())
                .Order(StringComparer.Ordinal)
                .ToList();
            Assert.True(
                references.SequenceEqual(["A-1", "A-2"]) || references.SequenceEqual(["B-1"]),
                $"Unexpected references: {string.Join(", ", references)}");
        }
    }

    public void Dispose() => _api.Dispose();

    private static async Task UploadAsync(HttpClient client, string day, CancellationToken ct) =>
        (await PostStatementAsync(client, day, $"OTHER-1,{day},10.00\n", ct)).EnsureSuccessStatusCode();

    private static async Task<HttpResponseMessage> PostStatementAsync(
        HttpClient client, string day, string lines, CancellationToken ct)
    {
        using var form = new MultipartFormDataContent
        {
            { new StringContent(day), "date" },
            { new ByteArrayContent(Encoding.UTF8.GetBytes($"external_reference,date,amount\n{lines}")), "file", "extrato.csv" },
        };
        return await client.PostAsync("/statements", form, ct);
    }

    private async Task ProcessAsync(JournalEntryPosted posted, CancellationToken ct)
    {
        await using var scope = fixture.Scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IJournalEntryPostedProcessor>()
            .ProcessAsync(Guid.NewGuid(), posted, ct);
    }

    private static JournalEntryPosted Deposit(DateOnly date) =>
        new(
            Guid.NewGuid(),
            date,
            DateTimeOffset.UtcNow,
            $"DEP-{Guid.NewGuid():N}",
            ReversalOf: null,
            [
                new PostedLine(Guid.NewGuid(), LedgerEvents.SettlementAccountCode, "Debit", 100m),
                new PostedLine(Guid.NewGuid(), "4.1.1.000001", "Credit", 100m),
            ]);
}
