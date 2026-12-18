using CoreBanking.Ledger.Domain.Entries;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CoreBanking.Ledger.Infrastructure.Persistence.Configurations;

internal sealed class JournalEntryConfiguration : IEntityTypeConfiguration<JournalEntry>
{
    public const string ReversalOfIndex = "UX_JournalEntries_ReversalOf";

    public void Configure(EntityTypeBuilder<JournalEntry> builder)
    {
        builder.ToTable("JournalEntries");

        builder.HasKey(e => e.Id).IsClustered(false);
        builder.Property(e => e.Id).ValueGeneratedNever();

        builder.Property(e => e.Description).HasMaxLength(JournalEntry.MaxDescriptionLength);
        builder.Property(e => e.ExternalReference).HasMaxLength(JournalEntry.MaxExternalReferenceLength);

        // Balance as of a date and the entries of one day (ADR 0006). Without INCLUDE, the optimizer ignored it.
        builder.HasIndex(e => e.BookingDate)
            .IncludeProperties(e => new { e.Id, e.RecordedAt, e.ExternalReference });

        // An entry can be reversed only once, even when two requests race.
        builder.HasIndex(e => e.ReversalOf)
            .IsUnique()
            .HasFilter("[ReversalOf] IS NOT NULL")
            .HasDatabaseName(ReversalOfIndex);
        builder.HasOne<JournalEntry>().WithMany().HasForeignKey(e => e.ReversalOf).OnDelete(DeleteBehavior.Restrict);

        // Postings are saved and loaded with their entry, through the private _postings list.
        builder.HasMany(e => e.Postings)
            .WithOne()
            .HasForeignKey("JournalEntryId")
            .IsRequired()
            .OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(e => e.Postings).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Ignore(e => e.AccountIds);
    }
}
