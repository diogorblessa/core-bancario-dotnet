using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace CoreBanking.Ledger.IntegrationTests.Api;

// Runs the real API in memory, with the ledger pointed at the test container.
public sealed class LedgerApiFactory(string connectionString) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.UseSetting("ConnectionStrings:Ledger", connectionString);
}
