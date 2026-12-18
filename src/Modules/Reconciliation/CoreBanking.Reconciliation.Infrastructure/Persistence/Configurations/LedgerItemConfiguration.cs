using CoreBanking.Reconciliation.Domain.LedgerItems;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CoreBanking.Reconciliation.Infrastructure.Persistence.Configurations;

internal sealed class LedgerItemConfiguration : IEntityTypeConfiguration<LedgerItem>
{
    public void Configure(EntityTypeBuilder<LedgerItem> builder)
    {
        builder.ToTable("LedgerItems");

        // One item per journal entry. Non-clustered, like every Guid key in the ledger.
        builder.HasKey(i => i.JournalEntryId).IsClustered(false);

        // The bank's reference is plain ASCII, so varchar is enough.
        builder.Property(i => i.ExternalReference).HasMaxLength(LedgerItem.MaxExternalReferenceLength).IsUnicode(false);

        // A reconciliation run reads every item of one date.
        builder.HasIndex(i => i.BookingDate).HasDatabaseName("IX_LedgerItems_BookingDate");
    }
}
