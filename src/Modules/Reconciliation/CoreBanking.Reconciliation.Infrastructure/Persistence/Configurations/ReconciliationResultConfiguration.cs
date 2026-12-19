using CoreBanking.Reconciliation.Domain.LedgerItems;
using CoreBanking.Reconciliation.Domain.Matching;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CoreBanking.Reconciliation.Infrastructure.Persistence.Configurations;

internal sealed class ReconciliationResultConfiguration : IEntityTypeConfiguration<ReconciliationResult>
{
    // Not in the domain record: the order in which the Reconciler formed the pairs, kept so a read returns them the same way.
    public const string Position = "Position";

    public void Configure(EntityTypeBuilder<ReconciliationResult> builder)
    {
        builder.ToTable("ReconciliationResults");

        // Clustered on (date, position): a run replaces the results of one date, and a read returns them in order.
        builder.Property<int>(Position).ValueGeneratedNever();
        builder.HasKey(nameof(ReconciliationResult.Date), Position);

        builder.Property(r => r.ExternalReference).HasMaxLength(LedgerItem.MaxExternalReferenceLength).IsUnicode(false);

        // As text, so a query in the database reads "Matched" instead of 0.
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
    }
}
