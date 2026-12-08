using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;

namespace CoreBanking.Ledger.IntegrationTests.Api;

// Runs the real API in memory, with the ledger pointed at the test container.
// Logs are also kept in memory, so tests can read them with Services.GetFakeLogCollector().
public sealed class LedgerApiFactory(string connectionString) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder
            .UseSetting("ConnectionStrings:Ledger", connectionString)
            .ConfigureLogging(logging => logging.AddFakeLogging());
}
