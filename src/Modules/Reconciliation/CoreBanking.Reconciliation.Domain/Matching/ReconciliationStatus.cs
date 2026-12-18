namespace CoreBanking.Reconciliation.Domain.Matching;

public enum ReconciliationStatus
{
    Matched,
    MissingInLedger,
    MissingInStatement,
    AmountMismatch,
}
