using CoreBanking.Reconciliation.Domain.Matching;

namespace CoreBanking.Reconciliation.Application.Abstractions;

public interface IReconciliationResultRepository
{
    // Deletes the results of the date and adds these ones.
    Task ReplaceAsync(DateOnly date, IReadOnlyList<ReconciliationResult> results, CancellationToken ct);

    // Deletes the results of one reference of the date and adds these ones. The other references keep theirs.
    Task ReplaceAsync(DateOnly date, string reference, IReadOnlyList<ReconciliationResult> results, CancellationToken ct);

    Task<IReadOnlyList<ReconciliationResult>> GetAsync(DateOnly date, CancellationToken ct);
}
