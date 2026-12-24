using CoreBanking.Api.Requests;
using CoreBanking.Credit.Infrastructure;
using CoreBanking.Credit.Infrastructure.Persistence;
using CoreBanking.Ledger.Infrastructure;
using CoreBanking.Ledger.Infrastructure.Persistence;
using CoreBanking.Testing.Auth;
using CoreBanking.Testing.Database;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using Testcontainers.MsSql;

namespace CoreBanking.RegulatoryReporting.Tests.EndToEnd;

// One SQL Server container per test class, and a new database per test: each scenario closes months since 2026-01,
// and a closed month cannot be reopened, so no two tests can share the books.
public sealed class SqlServerFixture : IAsyncLifetime
{
    private readonly MsSqlContainer _container =
        new MsSqlBuilder("mcr.microsoft.com/mssql/server:2025-CU11-GDR1-ubuntu-24.04@sha256:8b39805405ae65bd6342cc9e848ee8fe33f7af819b85899654610c368ebfb901").Build();

    public ValueTask InitializeAsync() => new(_container.StartAsync());

    // The real API in memory, on its own migrated database, with the ledger's and the credit's schemas as in the compose:
    // the init script creates the database and the logins, the migrations run as the migrator, and the API connects
    // with its own login. The script also creates a reconciliation database, which no test here uses.
    public async Task<ReportApiFactory> CreateApiAsync(CancellationToken ct)
    {
        var database = $"Report_{Guid.NewGuid():N}";
        var admin = _container.GetConnectionString();
        await DatabaseInitScript.RunAsync(admin, TestLogins.ScriptVariables(database, "CoreBankingReconciliationTests"), ct);

        var migrator = TestLogins.ConnectionString(admin, database, TestLogins.CoreBankingMigrator);
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Ledger"] = migrator,
                ["ConnectionStrings:Credit"] = migrator,
            })
            .Build();
        await using (var services = new ServiceCollection().AddLedgerModule(configuration).AddCreditModule(configuration)
            .BuildServiceProvider())
        {
            await using var scope = services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<LedgerDbContext>().Database.MigrateAsync(ct);
            await scope.ServiceProvider.GetRequiredService<CreditDbContext>().Database.MigrateAsync(ct);
        }

        return new ReportApiFactory(TestLogins.ConnectionString(admin, database, TestLogins.CoreBankingApi));
    }

    public ValueTask DisposeAsync() => _container.DisposeAsync();
}

// Both hosts have a global Program class, so a public type of the API's assembly names it here. The API's background
// services (outbox relay, credit resender, cleanups) are removed: the report only reads what is already booked.
public sealed class ReportApiFactory(string connectionString) : WebApplicationFactory<GrantLoanRequest>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder
            .UseTestJwtBearer()
            .UseSetting("ConnectionStrings:Ledger", connectionString)
            .UseSetting("ConnectionStrings:Credit", connectionString)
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
