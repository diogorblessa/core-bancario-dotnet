using CoreBanking.Ledger.Contracts.Periods;
using CoreBanking.Ledger.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace CoreBanking.Ledger.Infrastructure.Periods;

// A plain read, without the calendar's locks: the period can still close right after it. The ledger checks again
// when it posts, and a period that closes while the operation waits is the resender's case.
internal sealed class LedgerAccountingPeriodLookup(LedgerDbContext db) : IAccountingPeriodLookup
{
    public async Task<bool> IsClosedAsync(DateOnly date, CancellationToken ct)
    {
        var calendar = await db.AccountingCalendars.AsNoTracking().SingleAsync(ct);

        return calendar.LastClosed is { } last && date <= last.EndDate;
    }
}
