using CoreBanking.Ledger.Infrastructure;
using CoreBanking.Ledger.Infrastructure.Persistence;
using CoreBanking.Ledger.IntegrationTests.Api;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Testcontainers.MsSql;

namespace CoreBanking.Ledger.IntegrationTests.Infrastructure;

// One SQL Server container for every test in the collection, with the migrations applied once.
public sealed class SqlServerFixture : IAsyncLifetime
{
    private readonly MsSqlContainer _container =
        new MsSqlBuilder("mcr.microsoft.com/mssql/server:2025-latest").Build();

    private ServiceProvider? _services;

    private string? _connectionString;

    private LedgerApiFactory? _api;

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();

        _connectionString = new SqlConnectionStringBuilder(_container.GetConnectionString())
        {
            InitialCatalog = "CoreBankingTests",
        }.ConnectionString;

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Ledger"] = _connectionString })
            .Build();

        _services = new ServiceCollection()
            .AddLedgerModule(configuration)
            .BuildServiceProvider(validateScopes: true);

        await using var scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<LedgerDbContext>().Database.MigrateAsync();
    }

    // Each scope has its own DbContext, like one HTTP request in the API.
    public LedgerScope CreateScope() =>
        new((_services ?? throw new InvalidOperationException("Fixture not initialized.")).CreateAsyncScope());

    // For services that open their own scopes, such as the outbox relay.
    public IServiceScopeFactory Scopes =>
        (_services ?? throw new InvalidOperationException("Fixture not initialized.")).GetRequiredService<IServiceScopeFactory>();

    // Every POST from this client gets a new Idempotency-Key unless the test sets one.
    public HttpClient CreateApiClient() => Api.CreateDefaultClient(new IdempotencyKeyHandler());

    public HttpClient CreateApiClientWithoutKeys() => Api.CreateClient();

    // The API's root services, for tests that call HandlerRunner directly.
    public IServiceProvider ApiServices => Api.Services;

    // The API runs in memory, created once on first use and pointed at the same database.
    private LedgerApiFactory Api =>
        _api ??= new LedgerApiFactory(_connectionString ?? throw new InvalidOperationException("Fixture not initialized."));

    public async ValueTask DisposeAsync()
    {
        if (_api is not null)
        {
            await _api.DisposeAsync();
        }

        if (_services is not null)
        {
            await _services.DisposeAsync();
        }

        await _container.DisposeAsync();
    }
}
