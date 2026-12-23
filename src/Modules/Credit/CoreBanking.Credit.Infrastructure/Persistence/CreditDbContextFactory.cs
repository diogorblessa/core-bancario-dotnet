using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CoreBanking.Credit.Infrastructure.Persistence;

// Used only by "dotnet ef" at design time. Adding a migration reads the model and never connects,
// so the connection string only needs to be well formed.
internal sealed class CreditDbContextFactory : IDesignTimeDbContextFactory<CreditDbContext>
{
    public CreditDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<CreditDbContext>();
        options.UseCreditSqlServer("Server=localhost,1433;Database=CoreBanking;TrustServerCertificate=True");

        return new CreditDbContext(options.Options);
    }
}
