namespace CoreBanking.Reconciliation.Domain.Matching;

public sealed record ReconciliationResult(
    DateOnly Date,
    string ExternalReference,
    ReconciliationStatus Status,
    Guid? JournalEntryId,
    decimal? LedgerAmount,
    decimal? StatementAmount)
{
    // What the statement has beyond the ledger. A side without the item counts as zero.
    public decimal Difference => (StatementAmount ?? 0m) - (LedgerAmount ?? 0m);
}
