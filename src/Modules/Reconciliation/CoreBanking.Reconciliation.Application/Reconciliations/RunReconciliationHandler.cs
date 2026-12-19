using CoreBanking.Reconciliation.Application.Abstractions;
using CoreBanking.Reconciliation.Domain.Matching;

namespace CoreBanking.Reconciliation.Application.Reconciliations;

// Recomputes the reconciliation of one date from what is in the database. Does not save: the caller saves
// the results in the same transaction as the write that triggered the run.
public sealed class RunReconciliationHandler(
    IStatementRepository statements,
    ILedgerItemRepository items,
    IReconciliationResultRepository results,
    IReconciliationLock reconciliationLock)
{
    public async Task HandleAsync(DateOnly date, CancellationToken ct)
    {
        // The caller already holds the lock. Asking again costs nothing and keeps the run safe if called alone.
        await reconciliationLock.AcquireAsync(date, ct);

        // Without the bank's statement there is nothing to compare: items wait for the upload of their date.
        var statement = await statements.GetAsync(date, ct);
        if (statement is null)
        {
            return;
        }

        var ledgerItems = await items.GetByDateAsync(date, ct);
        await results.ReplaceAsync(date, Reconciler.Reconcile(statement, ledgerItems), ct);
    }
}
