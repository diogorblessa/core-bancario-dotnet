using CoreBanking.Credit.Infrastructure.Persistence;
using CoreBanking.Ledger.Application.Customers;
using CoreBanking.Ledger.Contracts.Postings;
using CoreBanking.Ledger.Infrastructure.Persistence;
using CoreBanking.Ledger.IntegrationTests.Api;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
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

    private WebApplicationFactory<Program>? _unavailableLedgerApi;

    private CustomerCreated? _customer;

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

        _customer = await scope.ServiceProvider.GetRequiredService<CreateCustomerHandler>()
            .HandleAsync(new CreateCustomerCommand("Cliente Fixture", TestCpf.Next()), CancellationToken.None);
    }

    // A ledger customer for tests that save contracts directly. Every contract must have one, as in production.
    public CustomerCreated Customer => _customer ?? throw new InvalidOperationException("Fixture not initialized.");

    // The API's own services. Each scope has its own DbContext, like one HTTP request.
    public AsyncServiceScope CreateScope() => Api.Services.CreateAsyncScope();

    // Every POST from this client gets a new Idempotency-Key unless the test sets one.
    public HttpClient CreateApiClient() => Api.CreateDefaultClient(new IdempotencyKeyHandler());

    public HttpClient CreateApiClientWithoutKeys() => Api.CreateClient();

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
