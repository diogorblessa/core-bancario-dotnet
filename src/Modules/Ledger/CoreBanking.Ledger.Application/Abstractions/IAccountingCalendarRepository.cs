using CoreBanking.Ledger.Domain.Periods;

namespace CoreBanking.Ledger.Application.Abstractions;

public interface IAccountingCalendarRepository
{
    // For postings: the calendar cannot be closed until the transaction that read it ends.
    Task<AccountingCalendar> GetAsync(CancellationToken ct);

    // For closing a period: one close at a time, and it waits for the postings that already read the calendar.
    Task<AccountingCalendar> GetForUpdateAsync(CancellationToken ct);
}
