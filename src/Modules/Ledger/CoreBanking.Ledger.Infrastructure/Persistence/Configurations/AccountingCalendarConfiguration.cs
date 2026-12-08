using CoreBanking.Ledger.Domain.Periods;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace CoreBanking.Ledger.Infrastructure.Persistence.Configurations;

internal sealed class AccountingCalendarConfiguration : IEntityTypeConfiguration<AccountingCalendar>
{
    // The ledger starts in January 2026 (ADR 0009): months of history for the demo data, nothing before it.
    public static readonly AccountingPeriod FirstPeriod = AccountingPeriod.Parse("2026-01");

    private static readonly ValueConverter<AccountingPeriod, string> PeriodConverter =
        new(p => p.ToString(), s => AccountingPeriod.Parse(s));

    public void Configure(EntityTypeBuilder<AccountingCalendar> builder)
    {
        builder.ToTable("AccountingCalendar");

        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();

        // Stored as "yyyy-MM" and read through AccountingPeriod.Parse, never as an invalid default(AccountingPeriod).
        builder.Property(c => c.FirstPeriod).HasConversion(PeriodConverter).HasMaxLength(7).IsUnicode(false);
        builder.Property(c => c.LastClosed).HasConversion(PeriodConverter).HasMaxLength(7).IsUnicode(false);

        builder.HasData(new { Id = 1, FirstPeriod });
    }
}
