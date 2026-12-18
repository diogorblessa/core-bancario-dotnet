namespace CoreBanking.StatementGenerator.Tests;

public class StatementBuilderTests
{
    private static readonly DateOnly Date = new(2026, 12, 18);

    private static LedgerEntryDto Entry(string reference, string side, decimal amount) =>
        new(Guid.NewGuid(), reference, Date, side, amount);

    private static readonly LedgerEntryDto[] ThreeDeposits =
    [
        Entry("DEP-1", "Debit", 100m),
        Entry("DEP-2", "Debit", 200m),
        Entry("DEP-3", "Debit", 300m),
    ];

    [Fact]
    public void NoDivergences_WritesOneLinePerEntry()
    {
        var lines = StatementBuilder.Build(ThreeDeposits, Date, drop: 0, mismatch: 0, extra: 0);

        Assert.Equal(
            [new("DEP-1", Date, 100m), new("DEP-2", Date, 200m), new StatementLine("DEP-3", Date, 300m)],
            lines);
    }

    // A credit on the settlement account is money leaving the bank: a withdrawal or a reversed deposit.
    [Fact]
    public void CreditEntry_IsNegative()
    {
        var lines = StatementBuilder.Build([Entry("SAQ-1", "Credit", 30m)], Date, drop: 0, mismatch: 0, extra: 0);

        Assert.Equal(-30m, Assert.Single(lines).Amount);
    }

    [Fact]
    public void Drop_RemovesFirstEntries()
    {
        var lines = StatementBuilder.Build(ThreeDeposits, Date, drop: 2, mismatch: 0, extra: 0);

        Assert.Equal(["DEP-3"], lines.Select(l => l.ExternalReference));
    }

    [Fact]
    public void Mismatch_AddsOneReal()
    {
        var lines = StatementBuilder.Build(ThreeDeposits, Date, drop: 1, mismatch: 1, extra: 0);

        Assert.Equal([201m, 300m], lines.Select(l => l.Amount));
    }

    [Fact]
    public void Extra_AppendsUnknownReferences()
    {
        var lines = StatementBuilder.Build(ThreeDeposits, Date, drop: 0, mismatch: 0, extra: 2);

        Assert.Equal(
            [new("EXTRA-20261218-1", Date, 10m), new StatementLine("EXTRA-20261218-2", Date, 20m)],
            lines.Skip(3));
    }

    [Fact]
    public void MoreDivergencesThanEntries_Throws()
    {
        Assert.Throws<ArgumentException>(
            () => StatementBuilder.Build(ThreeDeposits, Date, drop: 2, mismatch: 2, extra: 0));
    }

    [Fact]
    public void WriteCsv_UsesHeaderAndInvariantDecimal()
    {
        var previous = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("pt-BR");
        try
        {
            var writer = new StringWriter { NewLine = "\n" };

            StatementBuilder.WriteCsv(writer, [new("DEP-1", Date, 1234.5m), new StatementLine("SAQ-1", Date, -30m)]);

            Assert.Equal(
                "external_reference,date,amount\nDEP-1,2026-12-18,1234.50\nSAQ-1,2026-12-18,-30.00\n",
                writer.ToString());
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = previous;
        }
    }

    // The ledger accepts any text as a reference, so a comma or a quote must not break the columns.
    [Fact]
    public void WriteCsv_QuotesReferenceWithCommaOrQuote()
    {
        var writer = new StringWriter { NewLine = "\n" };

        StatementBuilder.WriteCsv(writer, [new("A,B", Date, 1m), new StatementLine("C\"D", Date, 2m)]);

        Assert.Equal(
            "external_reference,date,amount\n\"A,B\",2026-12-18,1.00\n\"C\"\"D\",2026-12-18,2.00\n",
            writer.ToString());
    }
}
