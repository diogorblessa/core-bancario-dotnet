using CoreBanking.Reconciliation.Service;
using CoreBanking.Testing.Auth;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CoreBanking.Reconciliation.IntegrationTests.Api;

// Runs the real reconciliation service in memory, pointed at the test container.
// Logs are also kept in memory, so tests can read them with Services.GetFakeLogCollector().
// The background services (consumer, cleanup) are removed: tests that need them run them directly.
public sealed class ReconciliationServiceFactory(string connectionString)
    : WebApplicationFactory<ReconciliationServiceAssembly>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder
            .UseTestJwtBearer()
            .UseSetting("ConnectionStrings:Reconciliation", connectionString)
            .ConfigureLogging(logging => logging.AddFakeLogging())
            .ConfigureTestServices(services =>
            {
                foreach (var descriptor in services.Where(IsCoreBankingHostedService).ToList())
                {
                    services.Remove(descriptor);
                }
            });

    // Every client starts with a token that has the four roles, so tests that are not about permissions need not set one.
    protected override void ConfigureClient(HttpClient client)
    {
        base.ConfigureClient(client);
        client.WithToken(TestTokens.Create(TestTokens.ReconciliationAudience, TestTokens.AllRoles));
    }

    private static bool IsCoreBankingHostedService(ServiceDescriptor descriptor) =>
        descriptor.ServiceType == typeof(IHostedService)
        && descriptor.ImplementationType?.Assembly.GetName().Name?.StartsWith("CoreBanking.", StringComparison.Ordinal) == true;
}
