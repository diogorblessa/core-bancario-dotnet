using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Application.Idempotency;

using Microsoft.EntityFrameworkCore;

namespace CoreBanking.Ledger.Infrastructure.Persistence.Repositories;

internal sealed class EfIdempotencyStore(LedgerDbContext db) : IIdempotencyStore
{
    // sp_getapplock locks a name, not a row, so it works before the record exists. With @LockOwner = 'Transaction'
    // SQL Server releases it on commit or rollback. It needs an open transaction.
    public async Task LockAsync(string key, CancellationToken ct)
    {
        var resource = $"idempotency:{key}";
        var results = await db.Database
            .SqlQuery<int>($"""
                DECLARE @result int;
                EXEC @result = sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive', @LockOwner = 'Transaction';
                SELECT @result AS Value;
                """)
            .ToListAsync(ct);

        // Below zero: the lock was not granted (timeout, cancellation or deadlock). The retry tries again.
        if (results[0] < 0)
        {
            throw new ConcurrencyConflictException();
        }
    }

    public Task<IdempotencyRecord?> FindAsync(string key, CancellationToken ct) =>
        db.IdempotencyRecords.SingleOrDefaultAsync(r => r.Key == key, ct);

    public void Add(IdempotencyRecord record) => db.IdempotencyRecords.Add(record);
}
