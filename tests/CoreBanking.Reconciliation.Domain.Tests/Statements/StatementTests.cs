using CoreBanking.Reconciliation.Domain.Statements;

namespace CoreBanking.Reconciliation.Domain.Tests.Statements;

public class StatementTests
{
    private static readonly DateOnly Date = new(2026, 12, 14);
    private static readonly DateTimeOffset UploadedAt = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_WithLineFromAnotherDate_Throws()
    {
        StatementLine[] lines =
        [
            new(2, "DEP-1", Date, 100m),
            new(3, "DEP-2", Date.AddDays(1), 50m),
        ];

        var ex = Assert.Throws<ReconciliationException>(() => Statement.Create(Date, UploadedAt, lines));

        Assert.Equal("statement.date_mismatch", ex.Code);
    }

    [Fact]
    public void Create_KeepsDateAndLines()
    {
        StatementLine[] lines = [new(2, "DEP-1", Date, 100m)];

        var statement = Statement.Create(Date, UploadedAt, lines);

        Assert.Equal(Date, statement.Date);
        Assert.Equal(UploadedAt, statement.UploadedAt);
        Assert.Equal(lines, statement.Lines);
    }
}
