using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CoreBanking.Reconciliation.Infrastructure.Persistence;

// Used only by "dotnet ef" at design time. Adding a migration reads the model and never connects,
// so the connection string only needs to be well formed.
internal sealed class ReconciliationDbContextFactory : IDesignTimeDbContextFactory<ReconciliationDbContext>
{
    public ReconciliationDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ReconciliationDbContext>();
        options.UseReconciliationSqlServer("Server=localhost,1433;Database=CoreBanking;TrustServerCertificate=True");

        return new ReconciliationDbContext(options.Options);
    }
}
