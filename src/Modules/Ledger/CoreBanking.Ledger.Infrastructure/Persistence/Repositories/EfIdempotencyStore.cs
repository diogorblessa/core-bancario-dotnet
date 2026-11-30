using CoreBanking.Ledger.Application.Idempotency;

using Microsoft.EntityFrameworkCore;

namespace CoreBanking.Ledger.Infrastructure.Persistence.Repositories;

internal sealed class EfIdempotencyStore(LedgerDbContext db) : IIdempotencyStore
{
    public Task<IdempotencyRecord?> FindAsync(string key, CancellationToken ct) =>
        db.IdempotencyRecords.SingleOrDefaultAsync(r => r.Key == key, ct);

    public void Add(IdempotencyRecord record) => db.IdempotencyRecords.Add(record);
}
