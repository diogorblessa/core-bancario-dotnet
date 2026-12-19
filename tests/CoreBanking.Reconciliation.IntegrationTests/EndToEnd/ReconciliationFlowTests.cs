using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

using CoreBanking.Reconciliation.Infrastructure.Persistence;
using CoreBanking.Reconciliation.IntegrationTests.Infrastructure;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CoreBanking.Reconciliation.IntegrationTests.EndToEnd;

// From a deposit in the ledger's API to the reconciliation in its own service, through the outbox, RabbitMQ and the
// consumer: two hosts, two databases, and the broker as the only link between them.
// The date is today's and shared with other tests, so every assertion filters by this test's references.
[Collection(ReconciliationCollection.Name)]
public sealed class ReconciliationFlowTests(ReconciliationFixture fixture)
{
    [Fact]
    public async Task DepositToReconciliation_ShowsAllFourStatuses()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var api = new FullApiFactory(fixture.Configuration);
        await using var service = new FullServiceFactory(fixture.Configuration);
        using var client = api.CreateClient();

        // Creating the client starts the host, and with it the consumer.
        using var reconciliation = service.CreateClient();
        var prefix = $"E2E-{Guid.NewGuid():N}";

        var accountId = await CreateAccountAsync(client, ct);
        var a = await DepositAsync(client, accountId, 100m, $"{prefix}-A", ct);
        var b = await DepositAsync(client, accountId, 200m, $"{prefix}-B", ct);
        var c = await DepositAsync(client, accountId, 300m, $"{prefix}-C", ct);
        var date = await WaitForLedgerItemsAsync([a, b, c], ct);

        var day = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var csv = $"external_reference,date,amount\n{prefix}-A,{day},100.00\n{prefix}-B,{day},199.00\n{prefix}-D,{day},50.00\n";
        using var form = new MultipartFormDataContent
        {
            { new StringContent(day), "date" },
            { new ByteArrayContent(Encoding.UTF8.GetBytes(csv)), "file", "extrato.csv" },
        };
        (await reconciliation.PostAsync("/statements", form, ct)).EnsureSuccessStatusCode();

        var view = await reconciliation.GetFromJsonAsync<JsonElement>($"/reconciliations?date={day}", ct);
        var statuses = view.GetProperty("items").EnumerateArray()
            .Where(i => i.GetProperty("externalReference").GetString()!.StartsWith(prefix, StringComparison.Ordinal))
            .ToDictionary(i => i.GetProperty("externalReference").GetString()!, i => i.GetProperty("status").GetString());

        Assert.Equal(
            new Dictionary<string, string?>
            {
                [$"{prefix}-A"] = "Matched",
                [$"{prefix}-B"] = "AmountMismatch",
                [$"{prefix}-C"] = "MissingInStatement",
                [$"{prefix}-D"] = "MissingInLedger",
            },
            statuses);
    }

    private static async Task<Guid> CreateAccountAsync(HttpClient client, CancellationToken ct)
    {
        var response = await SendAsync(
            client, "/customers", new { name = "Cliente Fictício", document = TestCpf.Next() }, ct);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("accountId").GetGuid();
    }

    private static async Task<Guid> DepositAsync(
        HttpClient client, Guid accountId, decimal amount, string externalReference, CancellationToken ct)
    {
        var response = await SendAsync(client, "/deposits", new { accountId, amount, externalReference }, ct);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("journalEntryId").GetGuid();
    }

    // The ledger's POSTs require an Idempotency-Key.
    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string path, object body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var response = await client.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return response;
    }

    // The relay and the consumer poll, so the items show up a little after the deposits. Returns their booking date.
    private async Task<DateOnly> WaitForLedgerItemsAsync(Guid[] journalEntryIds, CancellationToken ct)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
        while (true)
        {
            await using var scope = fixture.Scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ReconciliationDbContext>();
            var dates = await db.LedgerItems
                .Where(i => journalEntryIds.Contains(i.JournalEntryId))
                .Select(i => i.BookingDate)
                .ToListAsync(ct);

            if (dates.Count == journalEntryIds.Length)
            {
                return Assert.Single(dates.Distinct());
            }

            Assert.True(DateTimeOffset.UtcNow < deadline, $"Only {dates.Count} of {journalEntryIds.Length} ledger items arrived.");
            await Task.Delay(200, ct);
        }
    }
}
