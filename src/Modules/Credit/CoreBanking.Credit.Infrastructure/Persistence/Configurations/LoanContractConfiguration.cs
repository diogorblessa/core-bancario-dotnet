using CoreBanking.Credit.Domain.Loans;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CoreBanking.Credit.Infrastructure.Persistence.Configurations;

internal sealed class LoanContractConfiguration : IEntityTypeConfiguration<LoanContract>
{
    public const string RequestKeyIndex = "UX_LoanContracts_RequestKey";

    public void Configure(EntityTypeBuilder<LoanContract> builder)
    {
        builder.ToTable("LoanContracts");

        // Random Guids would fragment a clustered index, so the primary key is nonclustered.
        builder.HasKey(c => c.Id).IsClustered(false);
        builder.Property(c => c.Id).ValueGeneratedNever();

        // Same size as the ledger's account code. No foreign key to the ledger: the modules share only the database.
        builder.Property(c => c.CustomerAccountCode).HasMaxLength(20).IsUnicode(false);

        builder.Property(c => c.Status).HasConversion<string>().HasMaxLength(20).IsUnicode(false);

        // A ledger error code, such as "account.closed": ASCII only.
        builder.Property(c => c.RejectionCode).HasMaxLength(100).IsUnicode(false);

        // One contract per Idempotency-Key, enforced by the database. Same limit and binary collation as the ledger's
        // keys. nvarchar, because the header accepts any character and varchar would turn some of them into '?'.
        builder.Property(c => c.RequestKey).HasMaxLength(100).UseCollation("Latin1_General_100_BIN2");
        builder.HasIndex(c => c.RequestKey).IsUnique().HasDatabaseName(RequestKeyIndex);

        // SHA-256 in hexadecimal.
        builder.Property(c => c.RequestHash).HasMaxLength(64).IsUnicode(false);

        // Optimistic concurrency: an UPDATE only succeeds if the row still has the version that was read. The
        // installments have their own, because starting a payment changes only the installment's row.
        builder.Property<byte[]>("RowVersion").IsRowVersion();

        // Installments are saved and loaded with their contract, through the private _installments list.
        builder.OwnsMany(c => c.Installments, installments =>
        {
            installments.ToTable("Installments");
            installments.WithOwner().HasForeignKey("LoanContractId");
            installments.HasKey("LoanContractId", nameof(Installment.Number)).IsClustered(false);

            // The number comes from the schedule. Without this, EF Core would make it an IDENTITY.
            installments.Property(i => i.Number).ValueGeneratedNever();
            installments.Property(i => i.Status).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
            installments.Property<byte[]>("RowVersion").IsRowVersion();
        });
        builder.Navigation(c => c.Installments).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
