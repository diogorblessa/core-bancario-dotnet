using CoreBanking.Reconciliation.Domain.LedgerItems;

namespace CoreBanking.Reconciliation.Application.Abstractions;

public interface ILedgerItemRepository
{
    void Add(LedgerItem item);

    Task<IReadOnlyList<LedgerItem>> GetByDateAsync(DateOnly date, CancellationToken ct);

    // The items of one reference group, compared exactly, like the Reconciler groups them.
    Task<IReadOnlyList<LedgerItem>> GetByDateAndReferenceAsync(DateOnly date, string reference, CancellationToken ct);
}
