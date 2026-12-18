using System.Diagnostics;

using CoreBanking.Reconciliation.Domain.LedgerItems;
using CoreBanking.Reconciliation.Domain.Statements;

namespace CoreBanking.Reconciliation.Domain.Matching;

public static class Reconciler
{
    public static IReadOnlyList<ReconciliationResult> Reconcile(
        Statement statement,
        IReadOnlyList<LedgerItem> ledgerItems)
    {
        if (ledgerItems.Any(item => item.BookingDate != statement.Date))
        {
            throw new ReconciliationException(
                "reconciliation.date_mismatch",
                "Every ledger item must have the statement date.");
        }

        var itemsByReference = ledgerItems
            .OrderBy(item => item.RecordedAt)
            .ThenBy(item => item.JournalEntryId)
            .ToLookup(item => item.ExternalReference, StringComparer.Ordinal);

        var linesByReference = statement.Lines
            .OrderBy(line => line.LineNumber)
            .ToLookup(line => line.ExternalReference, StringComparer.Ordinal);

        var references = itemsByReference
            .Select(group => group.Key)
            .Union(linesByReference.Select(group => group.Key), StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);

        var results = new List<ReconciliationResult>();

        foreach (var reference in references)
        {
            foreach (var (item, line) in PairGroup(itemsByReference[reference], linesByReference[reference]))
            {
                results.Add(ToResult(statement.Date, reference, item, line));
            }
        }

        return results;
    }

    // Pairs the items and lines of one reference: equal amounts first, then the leftovers in order, then
    // whatever is still alone.
    private static IEnumerable<(LedgerItem? Item, StatementLine? Line)> PairGroup(
        IEnumerable<LedgerItem> items,
        IEnumerable<StatementLine> lines)
    {
        var freeItems = items.ToList();
        var freeLines = new List<StatementLine>();

        foreach (var line in lines)
        {
            var index = freeItems.FindIndex(item => item.Amount == line.Amount);

            if (index < 0)
            {
                freeLines.Add(line);
                continue;
            }

            yield return (freeItems[index], line);
            freeItems.RemoveAt(index);
        }

        var pairedCount = Math.Min(freeItems.Count, freeLines.Count);

        for (var i = 0; i < pairedCount; i++)
        {
            yield return (freeItems[i], freeLines[i]);
        }

        foreach (var item in freeItems.Skip(pairedCount))
        {
            yield return (item, null);
        }

        foreach (var line in freeLines.Skip(pairedCount))
        {
            yield return (null, line);
        }
    }

    private static ReconciliationResult ToResult(
        DateOnly date,
        string reference,
        LedgerItem? item,
        StatementLine? line)
    {
        var status = (item, line) switch
        {
            (not null, not null) when item.Amount == line.Amount => ReconciliationStatus.Matched,
            (not null, not null) => ReconciliationStatus.AmountMismatch,
            (not null, null) => ReconciliationStatus.MissingInStatement,
            (null, not null) => ReconciliationStatus.MissingInLedger,
            (null, null) => throw new UnreachableException("A pair always has an item or a line."),
        };

        return new ReconciliationResult(date, reference, status, item?.JournalEntryId, item?.Amount, line?.Amount);
    }
}
