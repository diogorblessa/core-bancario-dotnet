using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Application.Accounts;
using CoreBanking.Ledger.Application.Customers;
using CoreBanking.Ledger.Application.Deposits;
using CoreBanking.Ledger.Application.Entries;
using CoreBanking.Ledger.Application.Idempotency;
using CoreBanking.Ledger.Application.Periods;
using CoreBanking.Ledger.Application.Postings;
using CoreBanking.Ledger.Application.Queries;
using CoreBanking.Ledger.Application.Transfers;
using CoreBanking.Ledger.Application.Withdrawals;
using CoreBanking.Ledger.Contracts.Customers;
using CoreBanking.Ledger.Contracts.Periods;
using CoreBanking.Ledger.Contracts.Postings;
using CoreBanking.Ledger.Infrastructure.Customers;
using CoreBanking.Ledger.Infrastructure.Idempotency;
using CoreBanking.Ledger.Infrastructure.Outbox;
using CoreBanking.Ledger.Infrastructure.Periods;
using CoreBanking.Ledger.Infrastructure.Persistence;
using CoreBanking.Ledger.Infrastructure.Persistence.Repositories;
using CoreBanking.Ledger.Infrastructure.Postings;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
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

        // Handlers are scoped too, because they use the repositories. They need a TimeProvider from the host.
        services.AddScoped<PostingWorkflow>();
        services.AddScoped<CreateCustomerHandler>();
        services.AddScoped<DepositHandler>();
        services.AddScoped<WithdrawalHandler>();
        services.AddScoped<TransferHandler>();
        services.AddScoped<ReverseJournalEntryHandler>();
        services.AddScoped<PostByCodesHandler>();
        services.AddScoped<CloseAccountHandler>();
        services.AddScoped<CloseAccountingPeriodHandler>();
        services.AddScoped<GetAccountingPeriodHandler>();
        services.AddScoped<ListAccountingPeriodsHandler>();
        services.AddScoped<GetBalanceHandler>();
        services.AddScoped<GetBalanceByCodeHandler>();
        services.AddScoped<GetAccountEntriesHandler>();
        services.AddScoped<GetAccountDayEntriesHandler>();
        services.AddScoped<ListCustomersHandler>();
        services.AddScoped<GetCustomerHandler>();

        // Singleton: it opens a new scope for every attempt. Used by the HTTP API and by other modules' calls.
        services.AddSingleton<IdempotentExecutor>();

        // What other modules may call: the interfaces in Ledger.Contracts.
        services.AddSingleton<ILedgerPostingService, LedgerPostingService>();
        services.AddScoped<ICustomerLookup, LedgerCustomerLookup>();
        services.AddScoped<IAccountingPeriodLookup, LedgerAccountingPeriodLookup>();

        // Publishes the outbox every second. It opens a scope per cycle, because the DbContext is scoped.
        services.AddHostedService<OutboxRelay>();

        // Deletes idempotency records past the retention, once at startup and then every hour.
        services.AddHostedService<IdempotencyCleanup>();

        return services;
    }

    // The migrations history lives in the ledger schema too, so each module owns its migrations.
    // EF Core would log every failed save with SQL Server's message, which carries the CPF of a duplicate customer.
    // Nothing is lost: EfUnitOfWork translates the failures it knows, and whoever catches the others logs them.
    internal static DbContextOptionsBuilder UseLedgerSqlServer(this DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseSqlServer(
                connectionString,
                sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", LedgerDbContext.Schema))
            .ConfigureWarnings(warnings => warnings.Ignore(CoreEventId.SaveChangesFailed));
}
