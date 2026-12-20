using CoreBanking.Reconciliation.Application.Statements;
using CoreBanking.Reconciliation.Domain.Statements;

namespace CoreBanking.Reconciliation.Application.Tests.Statements;

public class StatementCsvParserTests
{
    private const string Header = "external_reference,date,amount";
    private static readonly DateOnly Date = new(2026, 12, 18);

    [Fact]
    public void ValidCsv_ParsesLines()
    {
        var lines = Parse(Header, "DEP-1,2026-12-18,100.00", " SAQ-1 , 2026-12-18 , -40.5 ");

        Assert.Equal(
            [new StatementLine(2, "DEP-1", Date, 100m), new StatementLine(3, "SAQ-1", Date, -40.5m)],
            lines);
    }

    [Fact]
    public void HeaderOnly_IsEmptyStatement()
    {
        Assert.Empty(Parse(Header));
    }

    [Fact]
    public void BlankLinesAtTheEnd_AreIgnored()
    {
        var lines = Parse(Header, "DEP-1,2026-12-18,100.00", "", "  ");

        Assert.Single(lines);
    }

    [Fact]
    public void BrazilianDecimal_IsRejected()
    {
        // The comma of "1.234,56" splits the amount, so the line has four fields.
        var ex = Assert.Throws<StatementRejectedException>(() => Parse(Header, "DEP-1,2026-12-18,1.234,56"));

        Assert.Equal("statement.invalid_lines", ex.Code);
        Assert.Equal(new StatementLineError(2, "invalid_field_count"), Assert.Single(ex.Errors));
    }

    [Theory]
    [InlineData("")]
    [InlineData("reference,date,amount")]
    [InlineData("DEP-1,2026-12-18,100.00")]
    public void MissingHeader_IsRejected(string firstLine)
    {
        var ex = Assert.Throws<StatementRejectedException>(() => Parse(firstLine));

        Assert.Equal("statement.missing_header", ex.Code);
        Assert.Empty(ex.Errors);
    }

    [Fact]
    public void LineFromAnotherDate_IsRejected()
    {
        var ex = Assert.Throws<StatementRejectedException>(() => Parse(Header, "DEP-1,2026-12-17,100.00"));

        Assert.Equal(new StatementLineError(2, "date_mismatch"), Assert.Single(ex.Errors));
    }

    [Theory]
    [InlineData("DEP-1,18/12/2026,100.00", "invalid_date")]
    [InlineData("DEP-1,2026-12-18,abc", "invalid_amount")]
    [InlineData("DEP-1,2026-12-18,0.00", "invalid_amount")]
    [InlineData("DEP-1,2026-12-18,10.001", "invalid_amount")]
    [InlineData("DEP-1,2026-12-18,1e3", "invalid_amount")]
    [InlineData("DEP-1,2026-12-18,100000000000000000.00", "invalid_amount")]
    [InlineData(" ,2026-12-18,100.00", "missing_reference")]
    [InlineData("DEP-1;2026-12-18;100.00", "invalid_field_count")]
    public void InvalidField_IsReportedWithItsCode(string line, string code)
    {
        var ex = Assert.Throws<StatementRejectedException>(() => Parse(Header, line));

        Assert.Equal(new StatementLineError(2, code), Assert.Single(ex.Errors));
    }

    [Fact]
    public void TooLongReference_IsRejected()
    {
        var reference = new string('R', 101);

        var ex = Assert.Throws<StatementRejectedException>(() => Parse(Header, $"{reference},2026-12-18,100.00"));

        Assert.Equal(new StatementLineError(2, "reference_too_long"), Assert.Single(ex.Errors));
    }

    [Fact]
    public void AllInvalidLines_AreReported()
    {
        var ex = Assert.Throws<StatementRejectedException>(() => Parse(
            Header,
            "DEP-1,2026-12-18,100.00",
            "DEP-2,2026-12-18,abc",
            "DEP-3,2026-12-18,30.00",
            "DEP-4,2026-12-17,40.00"));

        Assert.Equal("statement.invalid_lines", ex.Code);
        Assert.Equal([new StatementLineError(3, "invalid_amount"), new StatementLineError(5, "date_mismatch")], ex.Errors);
        Assert.Equal(2, ex.InvalidLineCount);
    }

    [Fact]
    public void ManyInvalidLines_ReportsFirst100AndTheTotal()
    {
        // A 5 MB file of blank lines would otherwise answer with millions of errors.
        var ex = Assert.Throws<StatementRejectedException>(() => Parse([Header, .. Enumerable.Repeat("x", 150), "DEP-1,2026-12-18,1.00"]));

        Assert.Equal(150, ex.InvalidLineCount);
        Assert.Equal(StatementCsvParser.MaxReportedErrors, ex.Errors.Count);
        Assert.Equal(2, ex.Errors[0].LineNumber);
        Assert.Equal(101, ex.Errors[^1].LineNumber);
    }

    [Fact]
    public void SameReferenceTwice_IsAccepted()
    {
        // A deposit and its reversal on the same day share the reference; the reconciler pairs them by amount.
        var lines = Parse(Header, "DEP-1,2026-12-18,100.00", "DEP-1,2026-12-18,-100.00");

        Assert.Equal(2, lines.Count);
    }

    // Every line is matched and stored on each upload. Above the limit the bank splits the file or asks for more.
    [Fact]
    public void LinesUpToTheLimit_AreAccepted()
    {
        var rows = Enumerable.Range(1, StatementCsvParser.MaxLines).Select(i => $"DEP-{i},2026-12-18,1.00");

        Assert.Equal(StatementCsvParser.MaxLines, Parse([Header, .. rows]).Count);
    }

    [Fact]
    public void LinesAboveTheLimit_AreRejected()
    {
        var rows = Enumerable.Range(1, StatementCsvParser.MaxLines + 1).Select(i => $"DEP-{i},2026-12-18,1.00");

        var ex = Assert.Throws<StatementRejectedException>(() => Parse([Header, .. rows]));

        Assert.Equal("statement.too_many_lines", ex.Code);
        Assert.Equal("The statement has more than 50000 lines.", ex.Message);
        Assert.Empty(ex.Errors);
    }

    private static IReadOnlyList<StatementLine> Parse(params string[] fileLines) =>
        StatementCsvParser.Parse(new StringReader(string.Join("\n", fileLines)), Date);
}
