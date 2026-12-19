using CoreBanking.Reconciliation.Domain.LedgerItems;
using CoreBanking.Reconciliation.Domain.Matching;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CoreBanking.Reconciliation.Infrastructure.Persistence.Configurations;

internal sealed class ReconciliationResultConfiguration : IEntityTypeConfiguration<ReconciliationResult>
{
    // Not in the domain record: the order in which the Reconciler formed the pairs inside a reference, kept so a read
    // returns them the same way.
    public const string Position = "Position";

    public void Configure(EntityTypeBuilder<ReconciliationResult> builder)
    {
        builder.ToTable("ReconciliationResults");

        // Clustered on (date, reference, position): a run replaces one date or one reference of it, and a read returns
        // the pairs in the Reconciler's order (by reference, then by position).
        builder.Property<int>(Position).ValueGeneratedNever();
        builder.HasKey(nameof(ReconciliationResult.Date), nameof(ReconciliationResult.ExternalReference), Position);

        // The reference is part of the key. EF Core compares it in memory like the database and the Reconciler do,
        // exactly, so "PIX-1" and "pix-1" at position 0 are two results, not one tracked twice.
        builder.Property(r => r.ExternalReference)
            .HasMaxLength(LedgerItem.MaxExternalReferenceLength)
            .UseCollation(ReconciliationDbContext.ReferenceCollation)
            .Metadata.SetValueComparer(new ValueComparer<string>(
                (a, b) => string.Equals(a, b, StringComparison.Ordinal),
                v => StringComparer.Ordinal.GetHashCode(v)));

        // As text, so a query in the database reads "Matched" instead of 0.
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
    }
}
