using System.Net;

using CoreBanking.Reconciliation.IntegrationTests.Infrastructure;

using Microsoft.Extensions.Configuration;

namespace CoreBanking.Reconciliation.IntegrationTests.Api;

[Collection(ReconciliationCollection.Name)]
public sealed class HealthEndpointTests(ReconciliationFixture fixture)
{
    // Nothing listens on port 1, so the connection is refused right away.
    private const string UnreachableDatabase =
        "Server=127.0.0.1,1;Database=CoreBankingReconciliation;Connect Timeout=1;TrustServerCertificate=True";

    // Liveness never touches the database, so it answers even when the database is unreachable.
    [Fact]
    public async Task Get_Health_WithoutDatabase_ReturnsOk()
    {
        await using var service = new ReconciliationServiceFactory(UnreachableDatabase);

        var response = await service.CreateClient().GetAsync("/health", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Get_HealthReady_WithDatabase_ReturnsHealthy()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var service = new ReconciliationServiceFactory(fixture.Configuration.GetConnectionString("Reconciliation")!);

        var response = await service.CreateClient().GetAsync("/health/ready", ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync(ct));
    }

    [Fact]
    public async Task Get_HealthReady_WithoutDatabase_Returns503()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var service = new ReconciliationServiceFactory(UnreachableDatabase);

        var response = await service.CreateClient().GetAsync("/health/ready", ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("Unhealthy", await response.Content.ReadAsStringAsync(ct));
    }
}
