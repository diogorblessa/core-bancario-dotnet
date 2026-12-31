using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;

using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Application.Postings;
using CoreBanking.Ledger.Domain;
using CoreBanking.Ledger.Domain.Customers;
using CoreBanking.Ledger.Infrastructure.Persistence;
using CoreBanking.Ledger.IntegrationTests.Api;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;
using CoreBanking.Testing.Observability;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CoreBanking.Ledger.IntegrationTests.Observability;

// What the API would send to the trace backend. Every request brings its own traceparent, so each test finds its spans
// by trace id.
[Collection(SqlServerCollection.Name)]
public sealed class TracingTests : IAsyncDisposable
{
    private readonly TelemetryCapture _capture = new();
    private readonly LedgerApiFactory _api;
    private readonly WebApplicationFactory<Program> _tracedApi;
    private readonly HttpClient _client;

    public TracingTests(SqlServerFixture fixture)
    {
        _api = new LedgerApiFactory(fixture.ApiConnectionString);
        _tracedApi = _api.WithWebHostBuilder(builder => builder.ConfigureTestServices(_capture.AddTo));
        _client = _tracedApi.CreateDefaultClient(new IdempotencyKeyHandler());
    }

    // Flag 00: the caller did not record its own trace. Ours is recorded anyway, or its deposits could not be followed.
    [Theory]
    [InlineData("01")]
    [InlineData("00")]
    public async Task Deposit_IsTracedWithItsSql(string flags)
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await _client.CreateCustomerAsync(ct);
        var traceId = NewTraceId();

        var response = await SendAsync(
            HttpMethod.Post, "/deposits", traceId, ct,
            new { accountId = customer.AccountId, amount = 10m, externalReference = "EXT-TRACE" }, flags);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var server = await WaitForRequestAsync(traceId, ct);
        Assert.Contains("/deposits", server.Name, StringComparison.Ordinal);
        Assert.Contains(_capture.Spans, s => s.TraceId == traceId && s.Kind == ActivityKind.Client);
    }

    // Older clients send Request-Id in the place of traceparent, with any format and size. It must not reach the outbox.
    [Fact]
    public async Task LegacyRequestIdHeader_DoesNotBreakTheDeposit()
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await _client.CreateCustomerAsync(ct);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/deposits")
        {
            Content = JsonContent.Create(new { accountId = customer.AccountId, amount = 10m, externalReference = "EXT-LEGACY" }),
        };
        request.Headers.Add("Request-Id", $"|{new string('a', 200)}.");

        var response = await _client.SendAsync(request, ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var entryId = (await response.Content.ReadFromJsonAsync<PostingResult>(ct))!.JournalEntryId.ToString();
        await using var scope = _tracedApi.Services.CreateAsyncScope();
        var outbox = await scope.ServiceProvider.GetRequiredService<LedgerDbContext>()
            .OutboxMessages.SingleAsync(m => m.Payload.Contains(entryId), ct);
        Assert.True(outbox.TraceParent is null or { Length: 55 });
    }

    // The compose calls it every 5 seconds: its traces would bury the ones people look for.
    [Theory]
    [InlineData("/health")]
    [InlineData("/health/ready")]
    public async Task HealthCheck_IsNotTraced(string path)
    {
        var ct = TestContext.Current.CancellationToken;
        var healthTraceId = NewTraceId();
        var laterTraceId = NewTraceId();

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, path, healthTraceId, ct)).StatusCode);

        // The span of a later request arrived, so the health check's had time to arrive too.
        await SendAsync(HttpMethod.Get, "/periods/2026-01", laterTraceId, ct);
        await WaitForRequestAsync(laterTraceId, ct);
        Assert.DoesNotContain(_capture.Spans, s => s.TraceId == healthTraceId);
    }

    // The CPF comes in the body of the first request and in the query string of the second.
    [Fact]
    public async Task CustomerDocument_IsNeverInASpan()
    {
        var ct = TestContext.Current.CancellationToken;
        var document = TestCpf.Next();
        var (create, search) = (NewTraceId(), NewTraceId());

        var created = await SendAsync(HttpMethod.Post, "/customers", create, ct, new { name = "Cliente Fictício", document });
        var found = await SendAsync(HttpMethod.Get, $"/customers?search={document}", search, ct);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(HttpStatusCode.OK, found.StatusCode);
        await WaitForRequestAsync(create, ct);
        await WaitForRequestAsync(search, ct);
        Assert.DoesNotContain(_capture.Spans, s => s.Text.Contains(document, StringComparison.Ordinal));
    }

    // Two requests with the same CPF pass the check together, and the unique index stops the second. SQL Server puts the
    // duplicate value in the error message.
    [Fact]
    public async Task DuplicateDocumentError_IsTracedWithoutTheDocument()
    {
        var ct = TestContext.Current.CancellationToken;
        var document = TestCpf.Next();
        await using var first = _tracedApi.Services.CreateAsyncScope();
        await using var second = _tracedApi.Services.CreateAsyncScope();
        first.ServiceProvider.GetRequiredService<ICustomerRepository>().Add(Customer.Register("Cliente A", CpfNumber.Parse(document)));
        second.ServiceProvider.GetRequiredService<ICustomerRepository>().Add(Customer.Register("Cliente B", CpfNumber.Parse(document)));
        await first.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(ct);

        // In the place of the request, whose span would be the parent of the SQL.
        using var request = new Activity("request") { ActivityTraceFlags = ActivityTraceFlags.Recorded }.Start();
        await Assert.ThrowsAsync<DomainException>(
            () => second.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(ct));

        var failed = await _capture.WaitForSpanAsync(
            s => s.TraceId == request.TraceId.ToHexString() && s.Status == ActivityStatusCode.Error, ct);
        Assert.Equal(ActivityKind.Client, failed.Kind);
        Assert.DoesNotContain(document, failed.Text, StringComparison.Ordinal);
    }

    // Nothing listens on port 1. Sending telemetry runs in the background and only loses its own data.
    [Fact]
    public async Task CollectorIsDown_ApiStartsAndAnswers()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var api = _api.WithWebHostBuilder(builder =>
            builder.UseSetting("OTEL_EXPORTER_OTLP_ENDPOINT", "http://127.0.0.1:1"));
        using var client = api.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/periods/2026-01", ct)).StatusCode);
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _tracedApi.DisposeAsync();
        await _api.DisposeAsync();
    }

    private static string NewTraceId() => ActivityTraceId.CreateRandom().ToHexString();

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method, string path, string traceId, CancellationToken ct, object? body = null, string flags = "01")
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Add("traceparent", $"00-{traceId}-{ActivitySpanId.CreateRandom().ToHexString()}-{flags}");
        request.Content = body is null ? null : JsonContent.Create(body);

        return await _client.SendAsync(request, ct);
    }

    private Task<CapturedSpan> WaitForRequestAsync(string traceId, CancellationToken ct) =>
        _capture.WaitForSpanAsync(s => s.TraceId == traceId && s.Kind == ActivityKind.Server, ct);
}
