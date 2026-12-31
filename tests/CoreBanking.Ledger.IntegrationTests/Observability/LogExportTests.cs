using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;

using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Domain;
using CoreBanking.Ledger.Domain.Customers;
using CoreBanking.Ledger.IntegrationTests.Api;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;
using CoreBanking.Testing.Observability;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace CoreBanking.Ledger.IntegrationTests.Observability;

// What the API would send to the log backend. LoggingTests covers what is logged; here, what leaves the host.
[Collection(SqlServerCollection.Name)]
public sealed class LogExportTests : IAsyncDisposable
{
    private readonly TelemetryCapture _capture = new();
    private readonly LedgerApiFactory _api;
    private readonly WebApplicationFactory<Program> _tracedApi;
    private readonly HttpClient _client;

    public LogExportTests(SqlServerFixture fixture)
    {
        _api = new LedgerApiFactory(fixture.ApiConnectionString);
        _tracedApi = _api.WithWebHostBuilder(builder => builder.ConfigureTestServices(_capture.AddTo));
        _client = _tracedApi.CreateDefaultClient(new IdempotencyKeyHandler());
    }

    // From the trace to its log lines, and from what the client knows (its Idempotency-Key) to the trace.
    [Fact]
    public async Task DepositLogs_CarryTheTraceAndTheIdempotencyKey()
    {
        var ct = TestContext.Current.CancellationToken;
        var customer = await _client.CreateCustomerAsync(ct);
        var (traceId, key) = (NewTraceId(), Guid.NewGuid().ToString());

        var response = await SendAsync(
            HttpMethod.Post, "/deposits", traceId, ct, new { accountId = customer.AccountId, amount = 10m, externalReference = "EXT-LOG" }, key);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Contains(_capture.Logs, l => l.TraceId == traceId && l.Text.Contains(key, StringComparison.Ordinal));
    }

    // The CPF comes in the body, in the query string and in the error of the unique index, when two requests with the
    // same CPF pass the check together.
    [Fact]
    public async Task CustomerDocument_IsNeverInALog()
    {
        var ct = TestContext.Current.CancellationToken;
        var (document, raced) = (TestCpf.Next(), CpfNumber.Parse(TestCpf.Next()));
        var (create, search) = (NewTraceId(), NewTraceId());

        var created = await SendAsync(HttpMethod.Post, "/customers", create, ct, new { name = "Cliente Fictício", document });
        var found = await SendAsync(HttpMethod.Get, $"/customers?search={document}", search, ct);
        await using var first = _tracedApi.Services.CreateAsyncScope();
        await using var second = _tracedApi.Services.CreateAsyncScope();
        first.ServiceProvider.GetRequiredService<ICustomerRepository>().Add(Customer.Register("Cliente A", raced));
        second.ServiceProvider.GetRequiredService<ICustomerRepository>().Add(Customer.Register("Cliente B", raced));
        await first.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(ct);
        await Assert.ThrowsAsync<DomainException>(
            () => second.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(ct));

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(HttpStatusCode.OK, found.StatusCode);

        // Without a line of each request, the absence below would prove nothing.
        Assert.Contains(_capture.Logs, l => l.TraceId == create);
        Assert.Contains(_capture.Logs, l => l.TraceId == search);
        Assert.DoesNotContain(_capture.Logs, l => l.Text.Contains(document, StringComparison.Ordinal));
        Assert.DoesNotContain(_capture.Logs, l => l.Text.Contains(raced.Value, StringComparison.Ordinal));
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _tracedApi.DisposeAsync();
        await _api.DisposeAsync();
    }

    private static string NewTraceId() => ActivityTraceId.CreateRandom().ToHexString();

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method, string path, string traceId, CancellationToken ct, object? body = null, string? key = null)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Add("traceparent", $"00-{traceId}-{ActivitySpanId.CreateRandom().ToHexString()}-01");
        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        request.Content = body is null ? null : JsonContent.Create(body);

        return await _client.SendAsync(request, ct);
    }
}
