using CoreBanking.Ledger.Infrastructure;
using CoreBanking.Ledger.Infrastructure.Persistence;
using CoreBanking.Reconciliation.Infrastructure;
using CoreBanking.Reconciliation.Infrastructure.Persistence;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using RabbitMQ.Client;

using Testcontainers.MsSql;
using Testcontainers.RabbitMq;

namespace CoreBanking.Reconciliation.IntegrationTests.Infrastructure;

// One SQL Server and one RabbitMQ for every test in the collection, same images as the compose.
// The services are built but never started: tests call the processor, the consumer and the cleanup directly.
public sealed class ReconciliationFixture : IAsyncLifetime
{
    private readonly MsSqlContainer _sqlServer =
        new MsSqlBuilder("mcr.microsoft.com/mssql/server:2025-latest").Build();

    private readonly RabbitMqContainer _rabbitMq =
        new RabbitMqBuilder("rabbitmq:4-management").Build();

    private ServiceProvider? _services;

    public IConfiguration Configuration { get; private set; } = new ConfigurationBuilder().Build();

    public IServiceProvider Services => _services ?? throw new InvalidOperationException("Fixture not initialized.");

    public IServiceScopeFactory Scopes => Services.GetRequiredService<IServiceScopeFactory>();

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_sqlServer.StartAsync(), _rabbitMq.StartAsync());

        // One database per service in the same container, as in the compose.
        Configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Ledger"] = Database("CoreBankingTests"),
                ["ConnectionStrings:Reconciliation"] = Database("CoreBankingReconciliationTests"),
                ["ConnectionStrings:RabbitMq"] = _rabbitMq.GetConnectionString(),
            })
            .Build();

        _services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(TimeProvider.System)
            .AddSingleton(Configuration)
            .AddReconciliationModule(Configuration)
            .BuildServiceProvider(validateScopes: true);

        await using var scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ReconciliationDbContext>().Database.MigrateAsync();

        // The end-to-end test also runs the ledger's API, which needs its own database.
        await using var ledger = new ServiceCollection().AddLedgerModule(Configuration).BuildServiceProvider();
        await using var ledgerScope = ledger.CreateAsyncScope();
        await ledgerScope.ServiceProvider.GetRequiredService<LedgerDbContext>().Database.MigrateAsync();
    }

    private string Database(string name) =>
        new SqlConnectionStringBuilder(_sqlServer.GetConnectionString()) { InitialCatalog = name }.ConnectionString;

    public Task<IConnection> ConnectToRabbitMqAsync(CancellationToken ct) =>
        new ConnectionFactory { Uri = new Uri(_rabbitMq.GetConnectionString()) }.CreateConnectionAsync(ct);

    // Closes every client connection from the broker's side, as a broker restart does.
    public async Task CloseRabbitMqConnectionsAsync(CancellationToken ct)
    {
        var result = await _rabbitMq.ExecAsync(["rabbitmqctl", "close_all_connections", "closed by test"], ct);
        Assert.Equal(0, result.ExitCode);
    }

    public async ValueTask DisposeAsync()
    {
        if (_services is not null)
        {
            await _services.DisposeAsync();
        }

        await _sqlServer.DisposeAsync();
        await _rabbitMq.DisposeAsync();
    }
}
