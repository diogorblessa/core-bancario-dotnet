namespace CoreBanking.Reconciliation.Application.Abstractions;

// Serializes everything that writes to one date: a statement upload and the ledger items of that date.
// Held until the transaction ends, so it requires an open transaction.
public interface IReconciliationLock
{
    Task AcquireAsync(DateOnly date, CancellationToken ct);
}
