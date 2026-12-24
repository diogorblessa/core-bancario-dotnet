namespace CoreBanking.Ledger.Contracts.Periods;

public interface IAccountingPeriodLookup
{
    // True when the date falls in a period the ledger has already closed. A posting on that date is refused with
    // entry.booking_date_in_closed_period.
    Task<bool> IsClosedAsync(DateOnly date, CancellationToken ct);
}
