using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Application.Periods;
using CoreBanking.Ledger.Domain;
using CoreBanking.Ledger.Domain.Periods;

namespace CoreBanking.Ledger.Application.Queries;

public sealed class ListAccountingPeriodsHandler(IAccountingCalendarRepository calendars, TimeProvider time)
{
    public async Task<AccountingCalendarView> HandleAsync(CancellationToken ct)
    {
        var calendar = await calendars.GetAsync(ct);
        var today = LedgerClock.Today(time);

        var periods = new List<AccountingPeriodView>();
        for (var period = calendar.FirstPeriod; period.StartDate <= today; period = period.Next())
        {
            periods.Add(new AccountingPeriodView(period.ToString(), calendar.IsClosed(period)));
        }

        periods.Reverse();

        return new AccountingCalendarView(
            calendar.NextToClose.ToString(), calendar.NextToClose.HasEnded(today), periods);
    }
}
