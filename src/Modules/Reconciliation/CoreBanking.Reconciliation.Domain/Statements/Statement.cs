namespace CoreBanking.Reconciliation.Domain.Statements;

public sealed class Statement
{
    private Statement(DateOnly date, DateTimeOffset uploadedAt, IReadOnlyList<StatementLine> lines)
    {
        Date = date;
        UploadedAt = uploadedAt;
        Lines = lines;
    }

    public DateOnly Date { get; }

    public DateTimeOffset UploadedAt { get; }

    public IReadOnlyList<StatementLine> Lines { get; }

    public static Statement Create(DateOnly date, DateTimeOffset uploadedAt, IReadOnlyList<StatementLine> lines)
    {
        if (lines.Any(line => line.Date != date))
        {
            throw new ReconciliationException(
                "statement.date_mismatch",
                "Every statement line must have the statement date.");
        }

        return new Statement(date, uploadedAt, lines);
    }
}
