using CoreBanking.Reconciliation.Application.Reconciliations;
using CoreBanking.Reconciliation.Domain.Matching;

namespace CoreBanking.Reconciliation.Application.Abstractions;

public interface IReconciliationResultRepository
{
    // Deletes the results of the date and adds these ones.
    Task ReplaceAsync(DateOnly date, IReadOnlyList<ReconciliationResult> results, CancellationToken ct);

    // Deletes the results of one reference of the date and adds these ones. The other references keep theirs.
    Task ReplaceAsync(DateOnly date, string reference, IReadOnlyList<ReconciliationResult> results, CancellationToken ct);

    // One page of the date's results with these statuses (none = all), in the Reconciler's order.
    Task<IReadOnlyList<ReconciliationItemView>> GetPageAsync(
        DateOnly date, IReadOnlyCollection<ReconciliationStatus> statuses, int skip, int take, CancellationToken ct);

    // How many results of the date have each status. Statuses with none are missing.
    Task<IReadOnlyDictionary<ReconciliationStatus, int>> CountByStatusAsync(DateOnly date, CancellationToken ct);
}
