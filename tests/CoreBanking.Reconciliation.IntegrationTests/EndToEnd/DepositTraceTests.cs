using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;

using CoreBanking.Ledger.Infrastructure.Outbox;
using CoreBanking.Reconciliation.IntegrationTests.Infrastructure;
using CoreBanking.Testing.Observability;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;

namespace CoreBanking.Reconciliation.IntegrationTests.EndToEnd;

// One deposit, one trace: the request, the outbox, the relay, RabbitMQ and the consumer in the other service.
[Collection(ReconciliationCollection.Name)]
public sealed class DepositTraceTests(ReconciliationFixture fixture)
{
    [Fact]
    public async Task Deposit_IsOneTraceUntilTheConsumerSavesIt()
    {
        var ct = TestContext.Current.CancellationToken;
        var capture = new TelemetryCapture();
        await using var api = new FullApiFactory(fixture.Configuration);

        // Listeners are global to the process: this host also sees the API's spans. With the capture in both, every
        // span would come twice.
        await using var service = new FullServiceFactory(fixture.Configuration);
        await using var tracedService = service.WithWebHostBuilder(builder => builder.ConfigureTestServices(capture.AddTo));
        using var client = api.CreateClient();

        // Creating the client starts the host, and with it the consumer.
        using var reconciliation = tracedService.CreateClient();
        var customer = await SendAsync(client, "/customers", new { name = "Cliente Fictício", document = TestCpf.Next() }, NewTraceId(), ct);
        var traceId = NewTraceId();

        await SendAsync(
            client, "/deposits", new { accountId = customer.GetProperty("accountId").GetGuid(), amount = 100m, externalReference = "TRACE-1" },
            traceId, ct);

        // The broker may deliver the message before the relay gets its confirm, so any of the three can be the last.
        var server = await capture.WaitForSpanAsync(s => s.TraceId == traceId && s.Kind == ActivityKind.Server, ct);
        await capture.WaitForSpanAsync(s => s.TraceId == traceId && s.Source == OutboxRelay.TelemetryName, ct);
        var deliver = await capture.WaitForSpanAsync(s => s.TraceId == traceId && s.Kind == ActivityKind.Consumer, ct);

        var spans = capture.Spans.Where(s => s.TraceId == traceId).ToList();
        Assert.Single(spans, s => s.Kind == ActivityKind.Server);
        Assert.Single(spans, s => s.Source == OutboxRelay.TelemetryName);
        Assert.Single(spans, s => s.Kind == ActivityKind.Producer);
        Assert.Contains(spans, s => s.Kind == ActivityKind.Client && s.ParentSpanId == deliver.SpanId);

        // No orphan: the parent of every span but the first is in the trace. A missing one would show as a broken trace.
        Assert.All(spans.Where(s => s != server), s => Assert.Contains(spans, parent => parent.SpanId == s.ParentSpanId));
    }

    private static string NewTraceId() => ActivityTraceId.CreateRandom().ToHexString();

    private static async Task<JsonElement> SendAsync(
        HttpClient client, string path, object body, string traceId, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        request.Headers.Add("traceparent", $"00-{traceId}-{ActivitySpanId.CreateRandom().ToHexString()}-01");
        var response = await client.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
    }
}
