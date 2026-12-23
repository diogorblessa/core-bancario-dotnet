using CoreBanking.Api.Requests;
using CoreBanking.Credit.Infrastructure.Persistence;
using CoreBanking.Ledger.Infrastructure.Persistence;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using Testcontainers.MsSql;

namespace CoreBanking.RegulatoryReporting.Tests.EndToEnd;

// One SQL Server container per test class, and a new database per test: each scenario closes months since 2026-01,
// and a closed month cannot be reopened, so no two tests can share the books.
public sealed class SqlServerFixture : IAsyncLifetime
{
    private readonly MsSqlContainer _container =
        new MsSqlBuilder("mcr.microsoft.com/mssql/server:2025-latest").Build();

    public ValueTask InitializeAsync() => new(_container.StartAsync());

    // The real API in memory, on its own migrated database, with the ledger's and the credit's schemas as in the compose.
    public async Task<ReportApiFactory> CreateApiAsync(CancellationToken ct)
    {
        var connectionString = new SqlConnectionStringBuilder(_container.GetConnectionString())
        {
            InitialCatalog = $"Report_{Guid.NewGuid():N}",
        }.ConnectionString;
        var api = new ReportApiFactory(connectionString);

        await using var scope = api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<LedgerDbContext>().Database.MigrateAsync(ct);
        await scope.ServiceProvider.GetRequiredService<CreditDbContext>().Database.MigrateAsync(ct);

        return api;
    }

    public ValueTask DisposeAsync() => _container.DisposeAsync();
}

// Both hosts have a global Program class, so a public type of the API's assembly names it here. The API's background
// services (outbox relay, credit resender, cleanups) are removed: the report only reads what is already booked.
public sealed class ReportApiFactory(string connectionString) : WebApplicationFactory<GrantLoanRequest>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder
            .UseSetting("ConnectionStrings:Ledger", connectionString)
            .UseSetting("ConnectionStrings:Credit", connectionString)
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
