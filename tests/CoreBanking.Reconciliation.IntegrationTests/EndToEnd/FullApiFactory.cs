using CoreBanking.Api.Requests;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace CoreBanking.Reconciliation.IntegrationTests.EndToEnd;

// The real ledger API with its background services running: the relay publishes the outbox to RabbitMQ, as in the
// compose. Both hosts have a global Program class, so any public type of the API's assembly names it here.
public sealed class FullApiFactory(IConfiguration configuration) : WebApplicationFactory<DepositRequest>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder
            .UseSetting("ConnectionStrings:Ledger", configuration.GetConnectionString("Ledger"))
            .UseSetting("ConnectionStrings:RabbitMq", configuration.GetConnectionString("RabbitMq"));
}
