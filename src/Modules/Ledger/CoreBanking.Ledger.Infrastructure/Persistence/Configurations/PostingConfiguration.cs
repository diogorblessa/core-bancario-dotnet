using CoreBanking.Ledger.Domain.Accounts;
using CoreBanking.Ledger.Domain.Entries;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CoreBanking.Ledger.Infrastructure.Persistence.Configurations;

internal sealed class PostingConfiguration : IEntityTypeConfiguration<Posting>
{
    public void Configure(EntityTypeBuilder<Posting> builder)
    {
        builder.ToTable("Postings");

        builder.HasKey(p => p.Id).IsClustered(false);
        builder.Property(p => p.Id).ValueGeneratedNever();

        builder.Property(p => p.Side).HasConversion<string>().HasMaxLength(10).IsUnicode(false);

        builder.HasOne<Account>().WithMany().HasForeignKey(p => p.AccountId).OnDelete(DeleteBehavior.Restrict);

        // Covers the balance sum, the statement and the day entries without reading the table (ADR 0006).
        // JournalEntryId is a shadow property, so the columns go by name.
        builder.HasIndex(p => p.AccountId)
            .IncludeProperties(nameof(Posting.Id), nameof(Posting.Side), nameof(Posting.Amount), "JournalEntryId");
    }
}
