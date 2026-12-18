using System.Globalization;

namespace CoreBanking.StatementGenerator;

public sealed record StatementLine(string ExternalReference, DateOnly Date, decimal Amount);

// Builds a fake external bank statement from the settlement account (1.1.2) entries of one day,
// with divergences on purpose so the reconciliation has something to find.
public static class StatementBuilder
{
    public static IReadOnlyList<StatementLine> Build(
        IReadOnlyList<LedgerEntryDto> entries, DateOnly date, int drop, int mismatch, int extra)
    {
        if (drop < 0 || mismatch < 0 || extra < 0)
        {
            throw new ArgumentException("Divergence counts cannot be negative.");
        }

        if (drop + mismatch > entries.Count)
        {
            throw new ArgumentException(
                $"drop ({drop}) + mismatch ({mismatch}) is more than the {entries.Count} entries of {date:yyyy-MM-dd}.");
        }

        // A debit on the settlement account is money coming in, so it is positive on the statement.
        var lines = entries
            .Skip(drop)
            .Select((e, i) => new StatementLine(
                e.ExternalReference!,
                e.BookingDate,
                (e.Side == "Debit" ? e.Amount : -e.Amount) + (i < mismatch ? 1.00m : 0m)))
            .ToList();

        for (var i = 1; i <= extra; i++)
        {
            lines.Add(new StatementLine($"EXTRA-{date:yyyyMMdd}-{i}", date, 10.00m * i));
        }

        return lines;
    }

    public static void WriteCsv(TextWriter writer, IEnumerable<StatementLine> lines)
    {
        writer.WriteLine("external_reference,date,amount");
        foreach (var line in lines)
        {
            writer.WriteLine(string.Join(
                ',',
                Quote(line.ExternalReference),
                line.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                line.Amount.ToString("F2", CultureInfo.InvariantCulture)));
        }
    }

    // RFC 4180: a field with a comma, a quote or a line break goes between quotes, with quotes doubled.
    private static string Quote(string field) =>
        field.AsSpan().IndexOfAny(",\"\r\n") >= 0 ? $"\"{field.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : field;
}
