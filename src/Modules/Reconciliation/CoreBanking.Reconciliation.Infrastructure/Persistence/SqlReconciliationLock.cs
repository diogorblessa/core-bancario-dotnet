using CoreBanking.Reconciliation.Application.Abstractions;

using Microsoft.EntityFrameworkCore;

namespace CoreBanking.Reconciliation.Infrastructure.Persistence;

// sp_getapplock locks a name, not a row, so it also covers a date that has no rows yet. With @LockOwner = 'Transaction'
// SQL Server releases it on commit or rollback, and the same transaction can ask for it again without waiting.
internal sealed class SqlReconciliationLock(ReconciliationDbContext db) : IReconciliationLock
{
    public async Task AcquireAsync(DateOnly date, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("The reconciliation lock requires an open transaction.");
        }

        var resource = $"reconciliation:{date:yyyy-MM-dd}";
        var results = await db.Database
            .SqlQuery<int>($"""
                DECLARE @result int;
                EXEC @result = sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive', @LockOwner = 'Transaction';
                SELECT @result AS Value;
                """)
            .ToListAsync(ct);

        // Below zero: not granted (timeout, cancellation or deadlock victim). The transaction rolls back, the API
        // answers 500 and the consumer sends the message to the retry queue.
        if (results[0] < 0)
        {
            throw new InvalidOperationException($"Lock {resource} was not granted ({results[0]}).");
        }
    }
}
