using CoreBanking.Ledger.Domain.Accounts;
using CoreBanking.Ledger.Domain.Entries;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CoreBanking.Ledger.Infrastructure.Persistence.Configurations;

internal sealed class PostingConfiguration : IEntityTypeConfiguration<Posting>
{
    public void Configure(EntityTypeBuilder<Posting> builder)
    {
        // The domain already refuses these values. The database refuses them too, for whatever writes without going
        // through the domain (DEBT-005). Side is compared byte for byte: the database's collation ignores case, and
        // comparing strings ignores trailing spaces, which DATALENGTH counts and LEN does not.
        builder.ToTable("Postings", table =>
        {
            table.HasCheckConstraint("CK_Postings_Amount_Positive", "[Amount] > 0");
            table.HasCheckConstraint(
                "CK_Postings_Side",
                "[Side] COLLATE Latin1_General_100_BIN2 IN ('Debit', 'Credit') AND DATALENGTH([Side]) = LEN([Side])");
        });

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
