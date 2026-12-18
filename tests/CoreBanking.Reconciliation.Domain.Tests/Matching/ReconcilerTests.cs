using CoreBanking.Reconciliation.Domain.LedgerItems;
using CoreBanking.Reconciliation.Domain.Matching;
using CoreBanking.Reconciliation.Domain.Statements;

namespace CoreBanking.Reconciliation.Domain.Tests.Matching;

public class ReconcilerTests
{
    private static readonly DateOnly DayD = new(2026, 12, 14);
    private static readonly DateOnly DayE = new(2026, 12, 15);
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ExactPair_IsMatched()
    {
        var item = Item("DEP-1", DayD, 100m);
        var statement = StatementOf(DayD, Line(2, "DEP-1", DayD, 100m));

        var result = Assert.Single(Reconciler.Reconcile(statement, [item]));

        Assert.Equal(
            new ReconciliationResult(DayD, "DEP-1", ReconciliationStatus.Matched, item.JournalEntryId, 100m, 100m),
            result);
    }

    [Fact]
    public void DifferentAmount_IsMismatch()
    {
        var item = Item("DEP-1", DayD, 100.00m);
        var statement = StatementOf(DayD, Line(2, "DEP-1", DayD, 99.99m));

        var result = Assert.Single(Reconciler.Reconcile(statement, [item]));

        Assert.Equal(
            new ReconciliationResult(
                DayD, "DEP-1", ReconciliationStatus.AmountMismatch, item.JournalEntryId, 100.00m, 99.99m),
            result);
    }

    [Fact]
    public void OnlyInLedger_IsMissingInStatement()
    {
        var item = Item("DEP-1", DayD, 100m);
        var statement = StatementOf(DayD);

        var result = Assert.Single(Reconciler.Reconcile(statement, [item]));

        Assert.Equal(
            new ReconciliationResult(
                DayD, "DEP-1", ReconciliationStatus.MissingInStatement, item.JournalEntryId, 100m, null),
            result);
    }

    [Fact]
    public void OnlyInStatement_IsMissingInLedger()
    {
        var statement = StatementOf(DayD, Line(2, "DEP-1", DayD, 100m));

        var result = Assert.Single(Reconciler.Reconcile(statement, []));

        Assert.Equal(
            new ReconciliationResult(DayD, "DEP-1", ReconciliationStatus.MissingInLedger, null, null, 100m),
            result);
    }

    [Fact]
    public void Reversal_OfMatchedDeposit_IsMissingInStatement()
    {
        // The deposit DEP-1 was booked and matched on day D. Its reversal is booked on day E, with the same
        // reference and the opposite amount, and day E's statement does not have it yet.
        var reversal = Item("DEP-1", DayE, -100m);
        var statement = StatementOf(DayE);

        var result = Assert.Single(Reconciler.Reconcile(statement, [reversal]));

        Assert.Equal(
            new ReconciliationResult(
                DayE, "DEP-1", ReconciliationStatus.MissingInStatement, reversal.JournalEntryId, -100m, null),
            result);
    }

    [Fact]
    public void SameDayDepositAndReversal_DepositMatchedReversalMissing()
    {
        var deposit = Item("R", DayD, 100m, minutesAfterBase: 0);
        var reversal = Item("R", DayD, -100m, minutesAfterBase: 5);
        var statement = StatementOf(DayD, Line(2, "R", DayD, 100m));

        var results = Reconciler.Reconcile(statement, [reversal, deposit]);

        Assert.Equal(
            [
                new ReconciliationResult(DayD, "R", ReconciliationStatus.Matched, deposit.JournalEntryId, 100m, 100m),
                new ReconciliationResult(
                    DayD, "R", ReconciliationStatus.MissingInStatement, reversal.JournalEntryId, -100m, null),
            ],
            results);
    }

    [Fact]
    public void SameReferenceTwice_PairsByAmountFirst()
    {
        var first = Item("R", DayD, 50m, minutesAfterBase: 0);
        var second = Item("R", DayD, 70m, minutesAfterBase: 5);
        var statement = StatementOf(DayD, Line(2, "R", DayD, 70m), Line(3, "R", DayD, 55m));

        var results = Reconciler.Reconcile(statement, [first, second]);

        Assert.Equal(
            [
                new ReconciliationResult(DayD, "R", ReconciliationStatus.Matched, second.JournalEntryId, 70m, 70m),
                new ReconciliationResult(
                    DayD, "R", ReconciliationStatus.AmountMismatch, first.JournalEntryId, 50m, 55m),
            ],
            results);
    }

    [Fact]
    public void Results_AreOrderedByReference()
    {
        var itemB = Item("B", DayD, 10m);
        var itemA = Item("A", DayD, 20m);
        var statement = StatementOf(DayD, Line(2, "C", DayD, 30m), Line(3, "A", DayD, 20m));

        var results = Reconciler.Reconcile(statement, [itemB, itemA]);

        Assert.Equal(["A", "B", "C"], results.Select(r => r.ExternalReference));
    }

    [Fact]
    public void ReferenceComparison_IsCaseSensitive()
    {
        var item = Item("dep-1", DayD, 100m);
        var statement = StatementOf(DayD, Line(2, "DEP-1", DayD, 100m));

        var results = Reconciler.Reconcile(statement, [item]);

        Assert.Equal(
            [ReconciliationStatus.MissingInLedger, ReconciliationStatus.MissingInStatement],
            results.Select(r => r.Status));
    }

    [Fact]
    public void ItemFromAnotherDate_Throws()
    {
        var item = Item("DEP-1", DayE, 100m);
        var statement = StatementOf(DayD);

        var ex = Assert.Throws<ReconciliationException>(() => Reconciler.Reconcile(statement, [item]));

        Assert.Equal("reconciliation.date_mismatch", ex.Code);
    }

    [Fact]
    public void EmptyStatement_AllItemsMissingInStatement()
    {
        var deposit = Item("DEP-1", DayD, 100m);
        var withdrawal = Item("SAQ-1", DayD, -30m);
        var statement = StatementOf(DayD);

        var results = Reconciler.Reconcile(statement, [deposit, withdrawal]);

        Assert.All(results, r => Assert.Equal(ReconciliationStatus.MissingInStatement, r.Status));
        Assert.Equal([deposit.JournalEntryId, withdrawal.JournalEntryId], results.Select(r => r.JournalEntryId));
    }

    private static LedgerItem Item(string reference, DateOnly date, decimal amount, int minutesAfterBase = 0) =>
        LedgerItem.Create(Guid.NewGuid(), reference, date, BaseTime.AddMinutes(minutesAfterBase), amount);

    private static StatementLine Line(int lineNumber, string reference, DateOnly date, decimal amount) =>
        new(lineNumber, reference, date, amount);

    private static Statement StatementOf(DateOnly date, params StatementLine[] lines) =>
        Statement.Create(date, BaseTime.AddDays(1), lines);
}
