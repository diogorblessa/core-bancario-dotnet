using CoreBanking.Ledger.Infrastructure;
using CoreBanking.Ledger.Infrastructure.Persistence;
using CoreBanking.Ledger.IntegrationTests.Api;
using CoreBanking.Testing.Auth;
using CoreBanking.Testing.Database;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Testcontainers.MsSql;

namespace CoreBanking.Ledger.IntegrationTests.Infrastructure;

// One SQL Server container for every test in the collection, with the migrations applied once.
// As in the compose: the init script creates the databases and the logins, the migrations run as the migrator, and the
// API connects with its own login. The tests' scopes connect with that login too, because the relay, the cleanup and
// the handlers run in them: a permission the API lacks fails the tests.
public sealed class SqlServerFixture : IAsyncLifetime
{
    public const string LedgerDatabase = "CoreBankingTests";

    // The init script creates both databases. Here the reconciliation's stays empty: only the permission tests look at it.
    public const string ReconciliationDatabase = "CoreBankingReconciliationTests";

    private readonly MsSqlContainer _container =
        new MsSqlBuilder("mcr.microsoft.com/mssql/server:2025-CU11-GDR1-ubuntu-24.04@sha256:8b39805405ae65bd6342cc9e848ee8fe33f7af819b85899654610c368ebfb901").Build();

    private ServiceProvider? _services;

    private LedgerApiFactory? _api;

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        await DatabaseInitScript.RunAsync(
            AdminConnectionString, TestLogins.ScriptVariables(LedgerDatabase, ReconciliationDatabase), CancellationToken.None);

        await using (var migrator = BuildServices(TestLogins.CoreBankingMigrator))
        await using (var scope = migrator.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<LedgerDbContext>().Database.MigrateAsync();
        }

        _services = BuildServices(TestLogins.CoreBankingApi);
    }

    private ServiceProvider BuildServices(string login)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Ledger"] = TestLogins.ConnectionString(AdminConnectionString, LedgerDatabase, login),
            })
            .Build();

        return new ServiceCollection()
            .AddLedgerModule(configuration)
            .BuildServiceProvider(validateScopes: true);
    }

    // sa, on master: for the init script and for checks across databases.
    public string AdminConnectionString => _container.GetConnectionString();

    // The login the API connects with (DEBT-007).
    public string ApiConnectionString =>
        TestLogins.ConnectionString(AdminConnectionString, LedgerDatabase, TestLogins.CoreBankingApi);

    // Each scope has its own DbContext, like one HTTP request in the API.
    public LedgerScope CreateScope() =>
        new((_services ?? throw new InvalidOperationException("Fixture not initialized.")).CreateAsyncScope());

    // For services that open their own scopes, such as the outbox relay.
    public IServiceScopeFactory Scopes =>
        (_services ?? throw new InvalidOperationException("Fixture not initialized.")).GetRequiredService<IServiceScopeFactory>();

    // Every POST from this client gets a new Idempotency-Key unless the test sets one.
    public HttpClient CreateApiClient() => Api.CreateDefaultClient(new IdempotencyKeyHandler());

    public HttpClient CreateApiClientWithoutKeys() => Api.CreateClient();

    // Only these roles, instead of all four.
    public HttpClient CreateApiClientAs(params string[] roles) =>
        CreateApiClient().WithToken(TestTokens.Create(TestTokens.LedgerAudience, roles));

    public HttpClient CreateAnonymousApiClient() => CreateApiClient().WithoutToken();

    // The API's root services, for tests that call HandlerRunner directly.
    public IServiceProvider ApiServices => Api.Services;

    // The API runs in memory, created once on first use and pointed at the same database.
    private LedgerApiFactory Api => _api ??= new LedgerApiFactory(ApiConnectionString);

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
