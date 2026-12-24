using System.Net;

using CoreBanking.Reconciliation.IntegrationTests.Infrastructure;
using CoreBanking.Testing.Auth;

using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

namespace CoreBanking.Reconciliation.IntegrationTests.Api;

// What a browser needs to let the frontend's page read this API.
[Collection(ReconciliationCollection.Name)]
public sealed class CorsTests(ReconciliationFixture fixture) : IDisposable
{
    private const string WebOrigin = "http://web.test";

    private readonly ReconciliationServiceFactory _api = new(fixture.Configuration.GetConnectionString("Reconciliation")!);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // The browser sends the preflight without the token, so it must not get a 401.
    [Fact]
    public async Task Preflight_FromAllowedOrigin_AllowsAuthorizationHeader()
    {
        var response = await PreflightAsync(WebOrigin);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal([WebOrigin], response.Headers.GetValues("Access-Control-Allow-Origin"));
        Assert.Contains("Authorization", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Headers")));
    }

    [Fact]
    public async Task Preflight_FromOtherOrigin_HasNoAllowOrigin()
    {
        var response = await PreflightAsync("http://other.test");

        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    // Without the header on errors too, the page would see a network failure instead of the ProblemDetails.
    [Theory]
    [InlineData("/reconciliations?date=x", true, HttpStatusCode.BadRequest)]
    [InlineData("/reconciliations?date=x", false, HttpStatusCode.Unauthorized)]
    public async Task Error_FromAllowedOrigin_CanBeRead(string path, bool withToken, HttpStatusCode expected)
    {
        var client = CreateClient();
        if (!withToken)
        {
            client.WithoutToken();
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, path) { Headers = { { "Origin", WebOrigin } } };
        var response = await client.SendAsync(request, Ct);

        Assert.Equal(expected, response.StatusCode);
        Assert.Equal([WebOrigin], response.Headers.GetValues("Access-Control-Allow-Origin"));
    }

    public void Dispose() => _api.Dispose();

    private HttpClient CreateClient() =>
        _api.WithWebHostBuilder(builder => builder.UseSetting("Cors:AllowedOrigins:0", WebOrigin)).CreateClient();

    private async Task<HttpResponseMessage> PreflightAsync(string origin)
    {
        using var request = new HttpRequestMessage(HttpMethod.Options, "/reconciliations?date=2026-04-01")
        {
            Headers =
            {
                { "Origin", origin },
                { "Access-Control-Request-Method", "GET" },
                { "Access-Control-Request-Headers", "authorization" },
            },
        };
        return await CreateClient().WithoutToken().SendAsync(request, Ct);
    }
}
