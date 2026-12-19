using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace CoreBanking.Reconciliation.IntegrationTests.EndToEnd;

// The real API with every background service running: the ledger's relay publishes to RabbitMQ and the
// reconciliation's consumer reads from it, as in the compose.
public sealed class FullApiFactory(IConfiguration configuration) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder
            .UseSetting("ConnectionStrings:Ledger", configuration.GetConnectionString("Ledger"))
            .UseSetting("ConnectionStrings:Reconciliation", configuration.GetConnectionString("Reconciliation"))
            .UseSetting("ConnectionStrings:RabbitMq", configuration.GetConnectionString("RabbitMq"));
}
