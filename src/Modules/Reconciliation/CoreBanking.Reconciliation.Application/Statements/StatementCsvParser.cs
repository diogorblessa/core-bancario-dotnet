using System.Globalization;

using CoreBanking.Reconciliation.Domain.LedgerItems;
using CoreBanking.Reconciliation.Domain.Statements;

namespace CoreBanking.Reconciliation.Application.Statements;

// Reads the bank's statement file. The file is accepted whole or rejected whole: storing only the valid lines
// would turn the dropped ones into "missing in statement" results that no one asked for.
public static class StatementCsvParser
{
    public const string Header = "external_reference,date,amount";

    // Enough to fix a file in a few passes. Without a cap, a 5 MB file of blank lines would build an answer
    // with millions of errors, many times larger than the upload.
    public const int MaxReportedErrors = 100;

    // Every upload matches and stores the whole statement in one transaction, holding the date's lock. Measured
    // before this limit: 209,697 lines (5 MB) took 38 s and about 925 MiB. The limit keeps an upload in seconds.
    public const int MaxLines = 50_000;

    // The largest value a decimal(19,2) column stores. Above it, saving would fail with a database error.
    private const decimal MaxAmount = 99_999_999_999_999_999.99m;

    public static IReadOnlyList<StatementLine> Parse(TextReader reader, DateOnly statementDate)
    {
        if (reader.ReadLine() != Header)
        {
            throw new StatementRejectedException(
                "statement.missing_header", $"The first line must be the header '{Header}'.", []);
        }

        var rows = new List<string>();
        while (reader.ReadLine() is { } row)
        {
            rows.Add(row);
        }

        // Editors often leave blank lines at the end of a file. Anywhere else, a blank line is an invalid line.
        while (rows.Count > 0 && string.IsNullOrWhiteSpace(rows[^1]))
        {
            rows.RemoveAt(rows.Count - 1);
        }

        if (rows.Count > MaxLines)
        {
            throw new StatementRejectedException(
                "statement.too_many_lines", $"The statement has more than {MaxLines} lines.", []);
        }

        var lines = new List<StatementLine>();
        var errors = new List<StatementLineError>();
        var invalidLineCount = 0;
        for (var i = 0; i < rows.Count; i++)
        {
            // The header is line 1, so the numbers match the ones an editor shows.
            var lineNumber = i + 2;
            var (line, error) = ParseLine(rows[i], lineNumber, statementDate);
            if (error is not null)
            {
                invalidLineCount++;
                if (errors.Count < MaxReportedErrors)
                {
                    errors.Add(new StatementLineError(lineNumber, error));
                }
            }
            else if (line is not null)
            {
                lines.Add(line);
            }
        }

        if (invalidLineCount > 0)
        {
            throw new StatementRejectedException(
                "statement.invalid_lines", $"The statement has {invalidLineCount} invalid line(s).", errors, invalidLineCount);
        }

        return lines;
    }

    // Returns the first problem of the line, in the order of the columns that matter most to the matching.
    private static (StatementLine? Line, string? Error) ParseLine(string row, int lineNumber, DateOnly statementDate)
    {
        // No quoting: a comma always separates fields, so "1.234,56" becomes a fourth field.
        var fields = row.Split(',', StringSplitOptions.TrimEntries);
        if (fields.Length != 3)
        {
            return (null, "invalid_field_count");
        }

        var (reference, dateText, amountText) = (fields[0], fields[1], fields[2]);

        if (!DateOnly.TryParseExact(dateText, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return (null, "invalid_date");
        }

        if (date != statementDate)
        {
            return (null, "date_mismatch");
        }

        // Digits, an optional sign and a dot. No thousands separator, no exponent, no currency symbol.
        if (!decimal.TryParse(amountText, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount)
            || amount == 0m
            || decimal.Round(amount, 2) != amount
            || Math.Abs(amount) > MaxAmount)
        {
            return (null, "invalid_amount");
        }

        if (reference.Length == 0)
        {
            return (null, "missing_reference");
        }

        // Same limit as the ledger's reference, so every reference the ledger accepts fits here.
        if (reference.Length > LedgerItem.MaxExternalReferenceLength)
        {
            return (null, "reference_too_long");
        }

        return (new StatementLine(lineNumber, reference, date, amount), null);
    }
}
