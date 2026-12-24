using CoreBanking.Testing.Auth;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CoreBanking.Ledger.IntegrationTests.Api;

// Runs the real API in memory, with the ledger pointed at the test container.
// Logs are also kept in memory, so tests can read them with Services.GetFakeLogCollector().
// The module's background services (outbox relay) are removed: tests that need them run them directly.
public sealed class LedgerApiFactory(string connectionString) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder
            .UseTestJwtBearer()
            .UseSetting("ConnectionStrings:Ledger", connectionString)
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
        client.WithToken(TestTokens.Create(TestTokens.LedgerAudience, TestTokens.AllRoles));
    }

    private static bool IsCoreBankingHostedService(ServiceDescriptor descriptor) =>
        descriptor.ServiceType == typeof(IHostedService)
        && descriptor.ImplementationType?.Assembly.GetName().Name?.StartsWith("CoreBanking.", StringComparison.Ordinal) == true;
}
