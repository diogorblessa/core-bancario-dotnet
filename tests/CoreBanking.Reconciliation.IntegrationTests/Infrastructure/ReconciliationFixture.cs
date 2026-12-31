using CoreBanking.Ledger.Infrastructure;
using CoreBanking.Ledger.Infrastructure.Persistence;
using CoreBanking.Reconciliation.Infrastructure;
using CoreBanking.Reconciliation.Infrastructure.Persistence;
using CoreBanking.Testing.Database;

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
    public const string LedgerDatabase = "CoreBankingTests";

    public const string ReconciliationDatabase = "CoreBankingReconciliationTests";

    private MsSqlContainer? _sqlServer;

    private readonly RabbitMqContainer _rabbitMq =
        new RabbitMqBuilder("rabbitmq:4.4.2-management@sha256:55a4d0c7057da93a9888eaba861745a673c863b6fd161e2bb01f0de4802c1df5").Build();

    private ServiceProvider? _services;

    public IConfiguration Configuration { get; private set; } = new ConfigurationBuilder().Build();

    public IServiceProvider Services => _services ?? throw new InvalidOperationException("Fixture not initialized.");

    public IServiceScopeFactory Scopes => Services.GetRequiredService<IServiceScopeFactory>();

    // sa, on master: for the init script and for the tests that create their own database.
    public string AdminConnectionString =>
        (_sqlServer ?? throw new InvalidOperationException("Fixture not initialized.")).GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        var sqlServer = SqlServerContainer.StartAsync();
        await Task.WhenAll(sqlServer, _rabbitMq.StartAsync());
        _sqlServer = await sqlServer;
        await DatabaseInitScript.RunAsync(
            AdminConnectionString, TestLogins.ScriptVariables(LedgerDatabase, ReconciliationDatabase), CancellationToken.None);
        await MigrateAsync(
            Login(LedgerDatabase, TestLogins.CoreBankingMigrator),
            Login(ReconciliationDatabase, TestLogins.ReconciliationMigrator));

        // One database per service in the same container, as in the compose. The hosts and the services the tests call
        // connect with the applications' logins, so a missing permission fails the tests.
        Configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Ledger"] = Login(LedgerDatabase, TestLogins.CoreBankingApi),
                ["ConnectionStrings:Reconciliation"] = Login(ReconciliationDatabase, TestLogins.ReconciliationService),
                ["ConnectionStrings:RabbitMq"] = _rabbitMq.GetConnectionString(),
            })
            .Build();

        _services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(TimeProvider.System)
            .AddSingleton(Configuration)
            .AddReconciliationModule(Configuration)
            .BuildServiceProvider(validateScopes: true);
    }

    // As the migrators. The end-to-end test also runs the ledger's API, which needs its own database.
    private static async Task MigrateAsync(string ledgerConnectionString, string reconciliationConnectionString)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Ledger"] = ledgerConnectionString,
                ["ConnectionStrings:Reconciliation"] = reconciliationConnectionString,
            })
            .Build();
        await using var services = new ServiceCollection()
            .AddLedgerModule(configuration)
            .AddReconciliationModule(configuration)
            .BuildServiceProvider();
        await using var scope = services.CreateAsyncScope();

        await scope.ServiceProvider.GetRequiredService<ReconciliationDbContext>().Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<LedgerDbContext>().Database.MigrateAsync();
    }

    private string Login(string database, string login) =>
        TestLogins.ConnectionString(AdminConnectionString, database, login);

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

        if (_sqlServer is not null)
        {
            await _sqlServer.DisposeAsync();
        }

        await _rabbitMq.DisposeAsync();
    }
}
