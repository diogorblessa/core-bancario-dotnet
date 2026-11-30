using CoreBanking.Ledger.Domain.Customers;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CoreBanking.Ledger.Infrastructure.Persistence.Configurations;

internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public const string DocumentIndex = "UX_Customers_Document";

    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("Customers");

        builder.HasKey(c => c.Id).IsClustered(false);
        builder.Property(c => c.Id).ValueGeneratedNever();

        builder.Property(c => c.Name).HasMaxLength(Customer.MaxNameLength);

        // Reading goes through CpfNumber.Parse, so an invalid value in the table fails loudly.
        builder.Property(c => c.Document)
            .HasConversion(d => d.Value, v => CpfNumber.Parse(v))
            .HasMaxLength(11)
            .IsFixedLength()
            .IsUnicode(false);
        builder.HasIndex(c => c.Document).IsUnique().HasDatabaseName(DocumentIndex);
    }
}
