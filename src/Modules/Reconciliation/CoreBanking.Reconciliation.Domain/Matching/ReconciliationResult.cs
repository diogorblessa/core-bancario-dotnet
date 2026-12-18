namespace CoreBanking.Reconciliation.Domain.Matching;

public sealed record ReconciliationResult(
    DateOnly Date,
    string ExternalReference,
    ReconciliationStatus Status,
    Guid? JournalEntryId,
    decimal? LedgerAmount,
    decimal? StatementAmount);
