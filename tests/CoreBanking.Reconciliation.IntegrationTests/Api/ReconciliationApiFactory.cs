using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace CoreBanking.Reconciliation.IntegrationTests.Api;

// Runs the real API in memory, with the reconciliation pointed at the test container. The ledger is not used here.
// The background services (relay, consumer, cleanups) are removed: tests that need them run them directly.
public sealed class ReconciliationApiFactory(string connectionString) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder
            .UseSetting("ConnectionStrings:Reconciliation", connectionString)
            .ConfigureTestServices(services =>
            {
                foreach (var descriptor in services.Where(IsCoreBankingHostedService).ToList())
                {
                    services.Remove(descriptor);
                }
            });

    private static bool IsCoreBankingHostedService(ServiceDescriptor descriptor) =>
        descriptor.ServiceType == typeof(IHostedService)
        && descriptor.ImplementationType?.Assembly.GetName().Name?.StartsWith("CoreBanking.", StringComparison.Ordinal) == true;
}
