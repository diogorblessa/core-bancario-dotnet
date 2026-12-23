using CoreBanking.Credit.Infrastructure.Persistence;
using CoreBanking.Ledger.Infrastructure.Persistence;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Testcontainers.MsSql;

namespace CoreBanking.Credit.IntegrationTests.Infrastructure;

// One SQL Server container for every test in the collection, with the ledger's and the credit's migrations applied to
// the same database.
public sealed class CreditFixture : IAsyncLifetime
{
    private readonly MsSqlContainer _container =
        new MsSqlBuilder("mcr.microsoft.com/mssql/server:2025-latest").Build();

    private CreditApiFactory? _api;

    private CreditApiFactory Api => _api ?? throw new InvalidOperationException("Fixture not initialized.");

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();

        _api = new CreditApiFactory(new SqlConnectionStringBuilder(_container.GetConnectionString())
        {
            InitialCatalog = "CoreBankingTests",
        }.ConnectionString);

        await using var scope = CreateScope();
        await scope.ServiceProvider.GetRequiredService<LedgerDbContext>().Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<CreditDbContext>().Database.MigrateAsync();
    }

    // The API's own services. Each scope has its own DbContext, like one HTTP request.
    public AsyncServiceScope CreateScope() => Api.Services.CreateAsyncScope();

    public async ValueTask DisposeAsync()
    {
        if (_api is not null)
        {
            await _api.DisposeAsync();
        }

        await _container.DisposeAsync();
    }
}
