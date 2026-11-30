using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Application.Idempotency;
using CoreBanking.Ledger.Infrastructure.Persistence;
using CoreBanking.Ledger.Infrastructure.Persistence.Repositories;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CoreBanking.Ledger.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddLedgerModule(this IServiceCollection services, IConfiguration configuration)
    {
        // Read when the first DbContext is created, so tests can still replace the connection string.
        services.AddDbContext<LedgerDbContext>(options => options.UseLedgerSqlServer(
            configuration.GetConnectionString("Ledger")
                ?? throw new InvalidOperationException("Connection string 'ConnectionStrings:Ledger' is missing.")));

        // Scoped: one instance per request, all sharing the same DbContext.
        services.AddScoped<IAccountRepository, EfAccountRepository>();
        services.AddScoped<IJournalEntryRepository, EfJournalEntryRepository>();
        services.AddScoped<ICustomerRepository, EfCustomerRepository>();
        services.AddScoped<IAccountingCalendarRepository, EfAccountingCalendarRepository>();
        services.AddScoped<IIdempotencyStore, EfIdempotencyStore>();
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();

        return services;
    }

    // The migrations history lives in the ledger schema too, so each module owns its migrations.
    internal static DbContextOptionsBuilder UseLedgerSqlServer(this DbContextOptionsBuilder options, string connectionString) =>
        options.UseSqlServer(
            connectionString,
            sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", LedgerDbContext.Schema));
}
