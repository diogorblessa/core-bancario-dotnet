using System.Net;

using CoreBanking.Reconciliation.IntegrationTests.Infrastructure;
using CoreBanking.Testing.Auth;

using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

namespace CoreBanking.Reconciliation.IntegrationTests.Api;

// Behind one public address, each API answers under a prefix, and whoever is in front of it does not strip the prefix.
[Collection(ReconciliationCollection.Name)]
public sealed class PathBaseTests(ReconciliationFixture fixture)
{
    private const string Prefix = "/api/reconciliation";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // A route with authorization besides the health: the prefix has to be gone before the routing.
    [Theory]
    [InlineData("/health", HttpStatusCode.OK)]
    [InlineData("/reconciliations", HttpStatusCode.BadRequest)]
    public async Task PathBase_ServesRoutesUnderPrefix(string path, HttpStatusCode expected)
    {
        await using var factory = new ReconciliationServiceFactory(fixture.Configuration.GetConnectionString("Reconciliation")!);
        await using var api = factory.WithWebHostBuilder(builder => builder.UseSetting("PathBase", Prefix));

        var response = await api.CreateClient().WithToken(TestTokens.Create(TestTokens.ReconciliationAudience, ["analyst"])).GetAsync(Prefix + path, Ct);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task PathBase_Empty_KeepsRootRoutes()
    {
        await using var api = new ReconciliationServiceFactory(fixture.Configuration.GetConnectionString("Reconciliation")!);
        var client = api.CreateClient();

        var root = await client.GetAsync("/health", Ct);
        var prefixed = await client.GetAsync(Prefix + "/health", Ct);

        Assert.Equal(HttpStatusCode.OK, root.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, prefixed.StatusCode);
    }
}
