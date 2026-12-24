using CoreBanking.Api.Requests;
using CoreBanking.Testing.Auth;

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
            .UseTestJwtBearer()
            .UseSetting("ConnectionStrings:Ledger", configuration.GetConnectionString("Ledger"))
            .UseSetting("ConnectionStrings:RabbitMq", configuration.GetConnectionString("RabbitMq"));

    // Every client starts with a token that has the four roles, so tests that are not about permissions need not set one.
    protected override void ConfigureClient(HttpClient client)
    {
        base.ConfigureClient(client);
        client.WithToken(TestTokens.Create(TestTokens.LedgerAudience, TestTokens.AllRoles));
    }
}
