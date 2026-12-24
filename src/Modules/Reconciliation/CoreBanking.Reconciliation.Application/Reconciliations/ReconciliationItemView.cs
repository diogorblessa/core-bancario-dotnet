using CoreBanking.Reconciliation.Domain.Matching;

namespace CoreBanking.Reconciliation.Application.Reconciliations;

// A reference can repeat in a date, so what identifies an item is the date, the reference and the position.
public sealed record ReconciliationItemView(
    DateOnly Date,
    string ExternalReference,
    int Position,
    ReconciliationStatus Status,
    Guid? JournalEntryId,
    decimal? LedgerAmount,
    decimal? StatementAmount,
    decimal Difference)
{
    public static ReconciliationItemView From(ReconciliationResult result, int position) =>
        new(
            result.Date,
            result.ExternalReference,
            position,
            result.Status,
            result.JournalEntryId,
            result.LedgerAmount,
            result.StatementAmount,
            result.Difference);
}
