using CoreBanking.Credit.Domain.Loans;

using Microsoft.EntityFrameworkCore;

namespace CoreBanking.Credit.Infrastructure.Persistence;

public sealed class CreditDbContext(DbContextOptions<CreditDbContext> options) : DbContext(options)
{
    public const string Schema = "credit";

    public DbSet<LoanContract> LoanContracts => Set<LoanContract>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CreditDbContext).Assembly);
    }

    // Every amount is a plain decimal, stored as decimal(19,2) like in the ledger. LoanContract.MaxAmount is its limit.
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.Properties<decimal>().HavePrecision(19, 2);
}
