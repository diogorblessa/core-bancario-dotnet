using CoreBanking.Reconciliation.Infrastructure.Persistence;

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

        return services;
    }

    // The migrations history lives in the reconciliation schema, so each module owns its migrations.
    internal static DbContextOptionsBuilder UseReconciliationSqlServer(this DbContextOptionsBuilder options, string connectionString) =>
        options.UseSqlServer(
            connectionString,
            sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", ReconciliationDbContext.Schema));
}
