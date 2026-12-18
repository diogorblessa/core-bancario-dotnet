namespace CoreBanking.Reconciliation.Domain.Statements;

public sealed class Statement
{
    private readonly List<StatementLine> _lines = [];

    // Used by EF Core to materialize statements from the database.
    private Statement()
    {
    }

    public DateOnly Date { get; private set; }

    public DateTimeOffset UploadedAt { get; private set; }

    public IReadOnlyList<StatementLine> Lines => _lines;

    public static Statement Create(DateOnly date, DateTimeOffset uploadedAt, IReadOnlyList<StatementLine> lines)
    {
        if (lines.Any(line => line.Date != date))
        {
            throw new ReconciliationException(
                "statement.date_mismatch",
                "Every statement line must have the statement date.");
        }

        var statement = new Statement { Date = date, UploadedAt = uploadedAt };
        statement._lines.AddRange(lines);
        return statement;
    }
}
