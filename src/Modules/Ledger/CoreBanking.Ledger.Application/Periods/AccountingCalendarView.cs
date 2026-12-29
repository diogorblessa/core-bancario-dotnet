namespace CoreBanking.Ledger.Application.Periods;

// Periods: from the first month of the ledger to the current one, newest first.
public sealed record AccountingCalendarView(
    string NextToClose, bool NextToCloseHasEnded, IReadOnlyList<AccountingPeriodView> Periods);
