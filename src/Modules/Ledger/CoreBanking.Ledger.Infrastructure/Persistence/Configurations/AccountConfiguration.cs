using CoreBanking.Ledger.Domain;
using CoreBanking.Ledger.Domain.Accounts;
using CoreBanking.Ledger.Domain.Customers;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CoreBanking.Ledger.Infrastructure.Persistence.Configurations;

internal sealed class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    // Fixed id so the seed is the same in every database.
    public static readonly Guid SettlementAccountId = new("00000000-0000-0000-0000-000000000112");

    public static readonly Guid LoansReceivableAccountId = new("00000000-0000-0000-0000-000000000161");

    public void Configure(EntityTypeBuilder<Account> builder)
    {
        // Only a customer account keeps a stored balance (ADR 0006), and it never goes below zero (DEBT-005).
        builder.ToTable("Accounts", table => table.HasCheckConstraint(
            "CK_Accounts_CustomerBalance_NonNegative", "[CustomerId] IS NULL OR [CurrentBalance] >= 0"));

        // Random Guids would fragment a clustered index, so the primary key is nonclustered.
        builder.HasKey(a => a.Id).IsClustered(false);
        builder.Property(a => a.Id).ValueGeneratedNever();

        builder.Property(a => a.Code).HasMaxLength(20).IsUnicode(false);
        builder.HasIndex(a => a.Code).IsUnique();

        // A customer account takes the customer name.
        builder.Property(a => a.Name).HasMaxLength(Customer.MaxNameLength);

        builder.Property(a => a.Nature).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(a => a.Type).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(a => a.Status).HasConversion<string>().HasMaxLength(20).IsUnicode(false);

        builder.HasOne<Customer>().WithMany().HasForeignKey(a => a.CustomerId).OnDelete(DeleteBehavior.Restrict);

        // Optimistic concurrency: an UPDATE only succeeds if the row still has the version that was read.
        builder.Property<byte[]>("RowVersion").IsRowVersion();

        builder.HasData(new
        {
            Id = SettlementAccountId,
            Code = ChartOfAccounts.SettlementAccount,
            Name = "Conta de liquidação",
            Nature = AccountNature.Asset,
            Type = AccountType.Internal,
            Status = AccountStatus.Active,
            CurrentBalance = Money.Zero,
        });

        builder.HasData(new
        {
            Id = LoansReceivableAccountId,
            Code = ChartOfAccounts.LoansReceivableAccount,
            Name = "Empréstimos a receber",
            Nature = AccountNature.Asset,
            Type = AccountType.Internal,
            Status = AccountStatus.Active,
            CurrentBalance = Money.Zero,
        });
    }
}
