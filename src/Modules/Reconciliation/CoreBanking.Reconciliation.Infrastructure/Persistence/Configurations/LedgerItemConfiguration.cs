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

        // nvarchar, like the ledger's column: varchar would turn characters outside Latin-1 into '?', and two different
        // references could then match.
        builder.Property(i => i.ExternalReference)
            .HasMaxLength(LedgerItem.MaxExternalReferenceLength)
            .UseCollation(ReconciliationDbContext.ReferenceCollation);

        // A full run reads every item of one date; a new item reads only its reference group.
        builder.HasIndex(i => new { i.BookingDate, i.ExternalReference }).HasDatabaseName("IX_LedgerItems_BookingDate_ExternalReference");
    }
}
