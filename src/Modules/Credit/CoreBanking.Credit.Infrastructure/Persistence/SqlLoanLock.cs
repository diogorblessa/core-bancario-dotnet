using CoreBanking.Credit.Application.Abstractions;

using Microsoft.EntityFrameworkCore;

namespace CoreBanking.Credit.Infrastructure.Persistence;

// sp_getapplock locks a name, like in the ledger's idempotency store. Here the owner is the session, not a transaction:
// the lock has to survive the commit that makes the contract pending. If the process dies, the connection drops and
// SQL Server releases it.
internal sealed class SqlLoanLock(CreditDbContext db) : ILoanLock
{
    public async Task<IAsyncDisposable> AcquireAsync(string name, CancellationToken ct)
    {
        // Keeps the same connection, which owns the lock, open until the release.
        await db.Database.OpenConnectionAsync(ct);

        try
        {
            var results = await db.Database
                .SqlQuery<int>($"""
                    DECLARE @result int;
                    EXEC @result = sp_getapplock @Resource = {name}, @LockMode = 'Exclusive', @LockOwner = 'Session';
                    SELECT @result AS Value;
                    """)
                .ToListAsync(ct);

            // Below zero: the lock was not granted (timeout, cancellation or deadlock).
            if (results[0] < 0)
            {
                throw new ConcurrencyConflictException();
            }
        }
        catch
        {
            await db.Database.CloseConnectionAsync();
            throw;
        }

        return new Releaser(db, name);
    }

    private sealed class Releaser(CreditDbContext db, string name) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            // Closing only returns the connection to the pool, still holding the lock, so it is released first.
            // No cancellation: a cancelled request must release it too.
            try
            {
                await db.Database.ExecuteSqlAsync(
                    $"EXEC sp_releaseapplock @Resource = {name}, @LockOwner = 'Session'", CancellationToken.None);
            }
            finally
            {
                await db.Database.CloseConnectionAsync();
            }
        }
    }
}
