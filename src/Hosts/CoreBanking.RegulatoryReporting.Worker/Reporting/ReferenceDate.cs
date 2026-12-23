using System.Globalization;

namespace CoreBanking.RegulatoryReporting.Worker.Reporting;

// The report's reference date (data-base) is always the last day of a month.
public static class ReferenceDate
{
    public static DateOnly Parse(string text)
    {
        if (!DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            throw new ArgumentException($"The reference date must be a date in the yyyy-MM-dd format: '{text}'.");
        }

        if (date != EndOfMonth(date))
        {
            throw new ArgumentException($"The reference date must be the last day of a month: '{text}'.");
        }

        return date;
    }

    public static DateOnly EndOfMonth(DateOnly date) => new(date.Year, date.Month, DateTime.DaysInMonth(date.Year, date.Month));
}
