using CoreBanking.Reconciliation.Domain.LedgerItems;
using CoreBanking.Reconciliation.Domain.Statements;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CoreBanking.Reconciliation.Infrastructure.Persistence.Configurations;

internal sealed class StatementConfiguration : IEntityTypeConfiguration<Statement>
{
    public void Configure(EntityTypeBuilder<Statement> builder)
    {
        builder.ToTable("Statements");

        // One statement per date: uploading a date again replaces it.
        builder.HasKey(s => s.Date);

        // Lines are saved, loaded and deleted with their statement, through the private _lines list.
        builder.OwnsMany(s => s.Lines, lines =>
        {
            lines.ToTable("StatementLines");

            // The line's date is the statement's date (the domain checks it), so it is also the foreign key.
            lines.Property(l => l.Date).HasColumnName("StatementDate");
            lines.WithOwner().HasForeignKey(l => l.Date);

            // Clustered on (date, line): a reconciliation reads the lines of one date, in file order.
            lines.HasKey(l => new { l.Date, l.LineNumber });

            // The number comes from the file. Without this, EF Core would make the int part of the key an IDENTITY.
            lines.Property(l => l.LineNumber).ValueGeneratedNever();
            lines.Property(l => l.ExternalReference)
                .HasMaxLength(LedgerItem.MaxExternalReferenceLength)
                .UseCollation(ReconciliationDbContext.ReferenceCollation);

            // A new ledger item reads only the lines of its reference.
            lines.HasIndex(l => new { l.Date, l.ExternalReference }).HasDatabaseName("IX_StatementLines_StatementDate_ExternalReference");
        });
        builder.Navigation(s => s.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
