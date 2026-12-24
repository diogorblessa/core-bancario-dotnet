using CoreBanking.Credit.Infrastructure;
using CoreBanking.Credit.Infrastructure.Persistence;
using CoreBanking.Ledger.Application.Customers;
using CoreBanking.Ledger.Contracts.Postings;
using CoreBanking.Ledger.Infrastructure;
using CoreBanking.Ledger.Infrastructure.Persistence;
using CoreBanking.Ledger.IntegrationTests.Api;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;
using CoreBanking.Testing.Auth;
using CoreBanking.Testing.Database;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Testcontainers.MsSql;

namespace CoreBanking.Credit.IntegrationTests.Infrastructure;

// One SQL Server container for every test in the collection, with the ledger's and the credit's migrations applied to
// the same database. As in the compose: the init script creates the database and the logins, the migrations run as the
// migrator, and the API connects with its own login, its scopes included.
public sealed class CreditFixture : IAsyncLifetime
{
    // The credit module lives in the ledger's database, in its own schema.
    public const string LedgerDatabase = "CoreBankingTests";

    private readonly MsSqlContainer _container =
        new MsSqlBuilder("mcr.microsoft.com/mssql/server:2025-CU11-GDR1-ubuntu-24.04@sha256:8b39805405ae65bd6342cc9e848ee8fe33f7af819b85899654610c368ebfb901").Build();

    private CreditApiFactory? _api;

    private WebApplicationFactory<Program>? _unavailableLedgerApi;

    private CustomerCreated? _customer;

    private CreditApiFactory Api => _api ?? throw new InvalidOperationException("Fixture not initialized.");

    // sa, on master: for the probes that look at other sessions, which no application login may see.
    public string AdminConnectionString => _container.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        await DatabaseInitScript.RunAsync(
            AdminConnectionString,
            TestLogins.ScriptVariables(LedgerDatabase, "CoreBankingReconciliationTests"),
            CancellationToken.None);
        await MigrateAsync(TestLogins.ConnectionString(AdminConnectionString, LedgerDatabase, TestLogins.CoreBankingMigrator));

        _api = new CreditApiFactory(
            TestLogins.ConnectionString(AdminConnectionString, LedgerDatabase, TestLogins.CoreBankingApi));

        await using var scope = CreateScope();
        _customer = await scope.ServiceProvider.GetRequiredService<CreateCustomerHandler>()
            .HandleAsync(new CreateCustomerCommand("Cliente Fixture", TestCpf.Next()), CancellationToken.None);
    }

    private static async Task MigrateAsync(string connectionString)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Ledger"] = connectionString,
                ["ConnectionStrings:Credit"] = connectionString,
            })
            .Build();
        await using var services = new ServiceCollection().AddLedgerModule(configuration).AddCreditModule(configuration)
            .BuildServiceProvider();
        await using var scope = services.CreateAsyncScope();

        await scope.ServiceProvider.GetRequiredService<LedgerDbContext>().Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<CreditDbContext>().Database.MigrateAsync();
    }

    // A ledger customer for tests that save contracts directly. Every contract must have one, as in production.
    public CustomerCreated Customer => _customer ?? throw new InvalidOperationException("Fixture not initialized.");

    // The API's own services. Each scope has its own DbContext, like one HTTP request.
    public AsyncServiceScope CreateScope() => Api.Services.CreateAsyncScope();

    // Every POST from this client gets a new Idempotency-Key unless the test sets one.
    public HttpClient CreateApiClient() => Api.CreateDefaultClient(new IdempotencyKeyHandler());

    public HttpClient CreateApiClientWithoutKeys() => Api.CreateClient();

    // Only these roles, instead of all four.
    public HttpClient CreateApiClientAs(params string[] roles) =>
        CreateApiClient().WithToken(TestTokens.Create(TestTokens.LedgerAudience, roles));

    // Another instance of the API, on the same database, where every credit call to the ledger fails with a timeout.
    public HttpClient CreateApiClientWithLedgerUnavailable() =>
        (_unavailableLedgerApi ??= Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(
            services => services.AddScoped<ILedgerPostingService, UnavailableLedger>())))
        .CreateDefaultClient(new IdempotencyKeyHandler());

    // Another instance of the API with an extra interceptor on the credit DbContext, to make a command fail on purpose.
    // The caller disposes it.
    public WebApplicationFactory<Program> WithCreditInterceptor(IInterceptor interceptor) =>
        Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(
            services => services.ConfigureDbContext<CreditDbContext>(options => options.AddInterceptors(interceptor))));

    public async ValueTask DisposeAsync()
    {
        if (_api is not null)
        {
            await _api.DisposeAsync();
        }

        await _container.DisposeAsync();
    }

    private sealed class UnavailableLedger : ILedgerPostingService
    {
        public Task<LedgerPostingResult> PostAsync(LedgerPostingRequest request, string idempotencyKey, CancellationToken ct) =>
            Task.FromException<LedgerPostingResult>(new TimeoutException("Ledger unavailable."));
    }
}
