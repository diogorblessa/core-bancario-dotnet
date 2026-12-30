using System.Net;

using CoreBanking.Ledger.IntegrationTests.Infrastructure;
using CoreBanking.Testing.Auth;

using Microsoft.AspNetCore.Hosting;

namespace CoreBanking.Ledger.IntegrationTests.Api;

// Behind one public address, each API answers under a prefix, and whoever is in front of it does not strip the prefix.
[Collection(SqlServerCollection.Name)]
public sealed class PathBaseTests(SqlServerFixture fixture)
{
    private const string Prefix = "/api/ledger";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // A route with authorization besides the health: the prefix has to be gone before the routing.
    [Theory]
    [InlineData("/health", HttpStatusCode.OK)]
    [InlineData("/periods/2999-12", HttpStatusCode.OK)]
    public async Task PathBase_ServesRoutesUnderPrefix(string path, HttpStatusCode expected)
    {
        await using var factory = new LedgerApiFactory(fixture.ApiConnectionString);
        await using var api = factory.WithWebHostBuilder(builder => builder.UseSetting("PathBase", Prefix));

        var response = await api.CreateClient().WithToken(TestTokens.Create(TestTokens.LedgerAudience, ["analyst"])).GetAsync(Prefix + path, Ct);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task PathBase_Empty_KeepsRootRoutes()
    {
        await using var api = new LedgerApiFactory(fixture.ApiConnectionString);
        var client = api.CreateClient();

        var root = await client.GetAsync("/health", Ct);
        var prefixed = await client.GetAsync(Prefix + "/health", Ct);

        Assert.Equal(HttpStatusCode.OK, root.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, prefixed.StatusCode);
    }
}
