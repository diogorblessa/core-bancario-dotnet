using CoreBanking.Reconciliation.Application.Abstractions;
using CoreBanking.Reconciliation.Application.LedgerItems;
using CoreBanking.Reconciliation.Application.Reconciliations;
using CoreBanking.Reconciliation.Application.Statements;
using CoreBanking.Reconciliation.Infrastructure.Inbox;
using CoreBanking.Reconciliation.Infrastructure.Messaging;
using CoreBanking.Reconciliation.Infrastructure.Persistence;
using CoreBanking.Reconciliation.Infrastructure.Persistence.Repositories;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CoreBanking.Reconciliation.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddReconciliationModule(this IServiceCollection services, IConfiguration configuration)
    {
        // Its own connection string from the start: extracting the module later changes only this value.
        // Read when the first DbContext is created, so tests can still replace the connection string.
        services.AddDbContext<ReconciliationDbContext>(options => options.UseReconciliationSqlServer(
            configuration.GetConnectionString("Reconciliation")
                ?? throw new InvalidOperationException("Connection string 'ConnectionStrings:Reconciliation' is missing.")));

        // Scoped: the consumer opens one scope per message, so each message gets its own DbContext.
        services.AddScoped<ILedgerItemRepository, EfLedgerItemRepository>();
        services.AddScoped<RegisterLedgerItemHandler>();
        services.AddScoped<IJournalEntryPostedProcessor, InboxJournalEntryPostedProcessor>();
        services.AddScoped<IStatementRepository, EfStatementRepository>();
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped<IngestStatementHandler>();
        services.AddScoped<IReconciliationResultRepository, EfReconciliationResultRepository>();
        services.AddScoped<IReconciliationLock, SqlReconciliationLock>();
        services.AddScoped<RunReconciliationHandler>();
        services.AddScoped<GetReconciliationHandler>();

        // Reads the ledger's events from RabbitMQ. Needs a TimeProvider from the host, like the ledger.
        services.AddHostedService<JournalEntryPostedConsumer>();

        // Deletes inbox rows past the retention, once at startup and then every hour.
        services.AddHostedService<ProcessedMessagesCleanup>();

        return services;
    }

    // The migrations history lives in the reconciliation schema, so each module owns its migrations.
    internal static DbContextOptionsBuilder UseReconciliationSqlServer(this DbContextOptionsBuilder options, string connectionString) =>
        options.UseSqlServer(
            connectionString,
            sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", ReconciliationDbContext.Schema));
}
