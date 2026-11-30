using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CoreBanking.Ledger.Infrastructure.Persistence;

// Used only by "dotnet ef" at design time. Adding a migration reads the model and never connects,
// so the connection string only needs to be well formed.
internal sealed class LedgerDbContextFactory : IDesignTimeDbContextFactory<LedgerDbContext>
{
    public LedgerDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<LedgerDbContext>();
        options.UseLedgerSqlServer("Server=localhost,1433;Database=CoreBanking;TrustServerCertificate=True");

        return new LedgerDbContext(options.Options);
    }
}
