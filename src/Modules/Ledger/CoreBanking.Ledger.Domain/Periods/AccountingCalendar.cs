namespace CoreBanking.Ledger.Domain.Periods;

public sealed class AccountingCalendar
{
    // The ledger has a single calendar, stored as one row.
    public int Id { get; private set; } = 1;

    // The first month of the ledger: nothing is booked before it, and it is the first period to close.
    public AccountingPeriod FirstPeriod { get; private set; }

    public AccountingPeriod? LastClosed { get; private set; }

    // Periods close in order, starting at the first period.
    public AccountingPeriod NextToClose => LastClosed?.Next() ?? FirstPeriod;

    // Used by EF Core to materialize the calendar from the database.
    private AccountingCalendar()
    {
    }

    public static AccountingCalendar StartingAt(AccountingPeriod firstPeriod) => new() { FirstPeriod = firstPeriod };

    public void EnsureCanBook(DateOnly bookingDate, DateOnly today)
    {
        if (bookingDate > today)
        {
            throw new DomainException("entry.booking_date_in_future", "Booking date cannot be in the future.");
        }

        if (bookingDate < FirstPeriod.StartDate)
        {
            throw new DomainException(
                "entry.booking_date_before_calendar_start", $"The ledger starts in {FirstPeriod}.");
        }

        if (LastClosed is { } closed && bookingDate <= closed.EndDate)
        {
            throw new DomainException("entry.booking_date_in_closed_period", $"Period {closed} is closed.");
        }
    }

    public void Close(AccountingPeriod period, DateOnly today)
    {
        if (IsClosed(period))
        {
            throw new DomainException("period.already_closed", $"Period {period} is already closed.");
        }

        if (period != NextToClose)
        {
            throw new DomainException("period.out_of_order", $"The next period to close is {NextToClose}.");
        }

        if (period.EndDate >= today)
        {
            throw new DomainException("period.not_ended", $"Period {period} has not ended yet.");
        }

        LastClosed = period;
    }

    public bool IsClosed(AccountingPeriod period) => LastClosed is { } last && period.EndDate <= last.EndDate;
}
