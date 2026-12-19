using CoreBanking.Reconciliation.Service;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace CoreBanking.Reconciliation.IntegrationTests.EndToEnd;

// The real reconciliation service with its background services running: the consumer reads the ledger's events from
// RabbitMQ into its own database, as in the compose.
public sealed class FullServiceFactory(IConfiguration configuration) : WebApplicationFactory<ReconciliationServiceAssembly>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder
            .UseSetting("ConnectionStrings:Reconciliation", configuration.GetConnectionString("Reconciliation"))
            .UseSetting("ConnectionStrings:RabbitMq", configuration.GetConnectionString("RabbitMq"));
}
