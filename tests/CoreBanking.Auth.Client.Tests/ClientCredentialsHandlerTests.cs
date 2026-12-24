using System.Net;
using System.Net.Http.Json;

using Microsoft.Extensions.Time.Testing;

namespace CoreBanking.Auth.Client.Tests;

public sealed class ClientCredentialsHandlerTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly FakeTokenEndpoint _endpoint = new();
    private readonly FakeApi _api = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Send_AddsBearerFromTokenEndpoint()
    {
        await CreateClient().GetAsync("/loans", Ct);

        Assert.Equal(["Bearer token-1"], _api.Authorizations);
        Assert.Equal(
            ["POST http://keycloak.test/token grant_type=client_credentials&client_id=worker&client_secret=s%26cret"],
            _endpoint.Requests);
    }

    [Fact]
    public async Task Send_ReusesTokenUntilSixtySecondsBeforeExpiry()
    {
        var client = CreateClient();

        await client.GetAsync("/loans", Ct);
        _time.Advance(TimeSpan.FromSeconds(FakeTokenEndpoint.ExpiresIn - 61));
        await client.GetAsync("/loans", Ct);

        Assert.Equal(["Bearer token-1", "Bearer token-1"], _api.Authorizations);
    }

    // A token about to expire could expire on the way to the API.
    [Fact]
    public async Task Send_RequestsNewTokenNearExpiry()
    {
        var client = CreateClient();

        await client.GetAsync("/loans", Ct);
        _time.Advance(TimeSpan.FromSeconds(FakeTokenEndpoint.ExpiresIn - 60));
        await client.GetAsync("/loans", Ct);

        Assert.Equal(["Bearer token-1", "Bearer token-2"], _api.Authorizations);
    }

    [Fact]
    public async Task Send_ConcurrentRequests_FetchOneToken()
    {
        var client = CreateClient();
        _endpoint.Hold();

        var requests = Enumerable.Range(0, 5).Select(_ => client.GetAsync("/loans", Ct)).ToList();
        _endpoint.Release();
        await Task.WhenAll(requests);

        Assert.Single(_endpoint.Requests);
        Assert.Equal(Enumerable.Repeat("Bearer token-1", 5), _api.Authorizations);
    }

    [Fact]
    public async Task TokenEndpointError_ThrowsWithStatus()
    {
        _endpoint.Status = HttpStatusCode.Unauthorized;

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => CreateClient().GetAsync("/loans", Ct));

        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
        // The reason Keycloak gives, without the secret that was sent.
        Assert.Contains("invalid_client", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("cret", error.Message, StringComparison.Ordinal);
        Assert.Empty(_api.Authorizations);
    }

    private HttpClient CreateClient()
    {
        var options = new ClientCredentialsOptions
        {
            TokenEndpoint = new Uri("http://keycloak.test/token"),
            ClientId = "worker",
            ClientSecret = "s&cret",
        };

        return new HttpClient(
            new ClientCredentialsHandler(options, new HttpMessageInvoker(_endpoint), _time) { InnerHandler = _api })
        {
            BaseAddress = new Uri("http://api.test"),
        };
    }

    // Answers token-1, token-2, ... While held, the answers wait, so requests can pile up.
    private sealed class FakeTokenEndpoint : HttpMessageHandler
    {
        public const int ExpiresIn = 300;

        private TaskCompletionSource _gate = CompletedGate();

        public List<string> Requests { get; } = [];

        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        public void Hold() => _gate = new TaskCompletionSource();

        public void Release() => _gate.SetResult();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = await request.Content!.ReadAsStringAsync(cancellationToken);
            Requests.Add($"{request.Method} {request.RequestUri} {body}");
            await _gate.Task;

            return Status == HttpStatusCode.OK
                ? new HttpResponseMessage(Status)
                {
                    Content = JsonContent.Create(new { access_token = $"token-{Requests.Count}", expires_in = ExpiresIn }),
                }
                : new HttpResponseMessage(Status) { Content = JsonContent.Create(new { error = "invalid_client" }) };
        }

        private static TaskCompletionSource CompletedGate()
        {
            var gate = new TaskCompletionSource();
            gate.SetResult();

            return gate;
        }
    }

    // Keeps the Authorization header of each request that reaches the API.
    private sealed class FakeApi : HttpMessageHandler
    {
        private readonly Lock _lock = new();

        public List<string> Authorizations { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (_lock)
            {
                Authorizations.Add(request.Headers.Authorization!.ToString());
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}
