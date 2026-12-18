using CoreBanking.Reconciliation.Domain.LedgerItems;

namespace CoreBanking.Reconciliation.Application.Abstractions;

public interface ILedgerItemRepository
{
    void Add(LedgerItem item);

    Task<IReadOnlyList<LedgerItem>> GetByDateAsync(DateOnly date, CancellationToken ct);
}
