using CoreBanking.Ledger.Domain.Periods;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace CoreBanking.Ledger.Infrastructure.Persistence.Configurations;

internal sealed class AccountingCalendarConfiguration : IEntityTypeConfiguration<AccountingCalendar>
{
    public void Configure(EntityTypeBuilder<AccountingCalendar> builder)
    {
        builder.ToTable("AccountingCalendar");

        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();

        // Stored as "yyyy-MM" and read through AccountingPeriod.Parse, never as an invalid default(AccountingPeriod).
        builder.Property(c => c.LastClosed)
            .HasConversion(new ValueConverter<AccountingPeriod, string>(p => p.ToString(), s => AccountingPeriod.Parse(s)))
            .HasMaxLength(7)
            .IsUnicode(false);

        builder.HasData(new { Id = 1 });
    }
}
