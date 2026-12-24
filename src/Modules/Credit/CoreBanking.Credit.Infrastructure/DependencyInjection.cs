using CoreBanking.Credit.Application.Abstractions;
using CoreBanking.Credit.Application.Loans;
using CoreBanking.Credit.Infrastructure.Persistence;
using CoreBanking.Credit.Infrastructure.Persistence.Repositories;
using CoreBanking.Credit.Infrastructure.Resending;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CoreBanking.Credit.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddCreditModule(this IServiceCollection services, IConfiguration configuration)
    {
        // Its own connection string, even though it points to the ledger's database today.
        // Read when the first DbContext is created, so tests can still replace the connection string.
        services.AddDbContext<CreditDbContext>(options => options.UseCreditSqlServer(
            configuration.GetConnectionString("Credit")
                ?? throw new InvalidOperationException("Connection string 'ConnectionStrings:Credit' is missing.")));

        services.AddScoped<ILoanContractRepository, EfLoanContractRepository>();
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped<ILoanLock, SqlLoanLock>();

        // ILedgerPostingService, ICustomerLookup, IAccountingPeriodLookup and TimeProvider come from the host.
        services.AddScoped<GrantLoanHandler>();
        services.AddScoped<PayInstallmentHandler>();
        services.AddScoped<ResendPendingPostingsHandler>();
        services.AddScoped<GetLoansHandler>();

        // Finishes the postings left pending by a technical failure.
        services.Configure<CreditOptions>(configuration.GetSection("Credit"));
        services.AddHostedService<PendingPostingsResender>();

        return services;
    }

    // The migrations history lives in the credit schema, so each module owns its migrations.
    internal static DbContextOptionsBuilder UseCreditSqlServer(this DbContextOptionsBuilder options, string connectionString) =>
        options.UseSqlServer(
            connectionString,
            sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", CreditDbContext.Schema));
}
