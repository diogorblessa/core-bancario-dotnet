using CoreBanking.Reconciliation.Application.Abstractions;
using CoreBanking.Reconciliation.Domain.LedgerItems;

namespace CoreBanking.Reconciliation.Application.Tests.Fakes;

public sealed class InMemoryLedgerItemRepository : ILedgerItemRepository
{
    public List<LedgerItem> Items { get; } = [];

    public void Add(LedgerItem item) => Items.Add(item);

    public Task<IReadOnlyList<LedgerItem>> GetByDateAsync(DateOnly date, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<LedgerItem>>(Items.Where(i => i.BookingDate == date).ToList());

    public Task<IReadOnlyList<LedgerItem>> GetByDateAndReferenceAsync(DateOnly date, string reference, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<LedgerItem>>(
            Items.Where(i => i.BookingDate == date && string.Equals(i.ExternalReference, reference, StringComparison.Ordinal)).ToList());
}
