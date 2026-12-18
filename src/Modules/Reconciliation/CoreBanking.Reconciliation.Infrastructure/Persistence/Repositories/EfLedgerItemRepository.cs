using CoreBanking.Reconciliation.Application.Abstractions;
using CoreBanking.Reconciliation.Domain.LedgerItems;

using Microsoft.EntityFrameworkCore;

namespace CoreBanking.Reconciliation.Infrastructure.Persistence.Repositories;

internal sealed class EfLedgerItemRepository(ReconciliationDbContext db) : ILedgerItemRepository
{
    public void Add(LedgerItem item) => db.LedgerItems.Add(item);

    public async Task<IReadOnlyList<LedgerItem>> GetByDateAsync(DateOnly date, CancellationToken ct) =>
        await db.LedgerItems.Where(i => i.BookingDate == date).ToListAsync(ct);
}
