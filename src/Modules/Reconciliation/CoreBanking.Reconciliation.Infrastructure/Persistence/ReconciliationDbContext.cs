using CoreBanking.Reconciliation.Domain.LedgerItems;
using CoreBanking.Reconciliation.Domain.Matching;
using CoreBanking.Reconciliation.Domain.Statements;
using CoreBanking.Reconciliation.Infrastructure.Inbox;

using Microsoft.EntityFrameworkCore;

namespace CoreBanking.Reconciliation.Infrastructure.Persistence;

public sealed class ReconciliationDbContext(DbContextOptions<ReconciliationDbContext> options) : DbContext(options)
{
    public const string Schema = "reconciliation";

    public DbSet<LedgerItem> LedgerItems => Set<LedgerItem>();

    public DbSet<ProcessedMessage> ProcessedMessages => Set<ProcessedMessage>();

    public DbSet<Statement> Statements => Set<Statement>();

    public DbSet<ReconciliationResult> ReconciliationResults => Set<ReconciliationResult>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ReconciliationDbContext).Assembly);
    }

    // This module has no Money type: every amount is a plain decimal, stored as decimal(19,2) like in the ledger.
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.Properties<decimal>().HavePrecision(19, 2);
}
