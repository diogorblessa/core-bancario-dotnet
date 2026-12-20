using CoreBanking.Reconciliation.Domain.LedgerItems;
using CoreBanking.Reconciliation.Domain.Matching;
using CoreBanking.Reconciliation.Domain.Statements;
using CoreBanking.Reconciliation.Infrastructure.Inbox;

using Microsoft.EntityFrameworkCore;

namespace CoreBanking.Reconciliation.Infrastructure.Persistence;

public sealed class ReconciliationDbContext(DbContextOptions<ReconciliationDbContext> options) : DbContext(options)
{
    public const string Schema = "reconciliation";

    // References are grouped and compared exactly (ordinal) by the Reconciler. A binary collation makes the database
    // compare them the same way, so "PIX-1" and "pix-1" are two keys and a query for one never returns the other.
    // One difference stays: SQL Server ignores trailing spaces in any collation. It never matters because every
    // reference is trimmed before it is stored (LedgerItem.Create, the statement parser, the ReconcileByReference
    // migration for older rows).
    public const string ReferenceCollation = "Latin1_General_100_BIN2";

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
