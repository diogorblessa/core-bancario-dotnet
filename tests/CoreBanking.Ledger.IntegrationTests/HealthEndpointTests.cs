using System.Net;

using CoreBanking.Ledger.IntegrationTests.Api;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;

using Microsoft.AspNetCore.Mvc.Testing;

namespace CoreBanking.Ledger.IntegrationTests;

[Collection(SqlServerCollection.Name)]
public class HealthEndpointTests(SqlServerFixture fixture)
{
    // Liveness: answers without a connection string, so it never touches the database.
    [Fact]
    public async Task Get_Health_ReturnsOk()
    {
        using var factory = new WebApplicationFactory<Program>();

        var response = await factory.CreateClient().GetAsync("/health", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Get_HealthReady_WithDatabase_ReturnsHealthy()
    {
        var ct = TestContext.Current.CancellationToken;

        var response = await fixture.CreateApiClient().GetAsync("/health/ready", ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync(ct));
    }

    [Fact]
    public async Task Get_HealthReady_WithoutDatabase_Returns503()
    {
        var ct = TestContext.Current.CancellationToken;
        // Nothing listens on port 1, so the connection is refused right away.
        using var factory = new LedgerApiFactory(
            "Server=127.0.0.1,1;Database=CoreBanking;Connect Timeout=1;TrustServerCertificate=True");

        var response = await factory.CreateClient().GetAsync("/health/ready", ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("Unhealthy", await response.Content.ReadAsStringAsync(ct));
    }
}
