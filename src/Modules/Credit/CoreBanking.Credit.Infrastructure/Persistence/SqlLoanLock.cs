using CoreBanking.Credit.Application.Abstractions;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CoreBanking.Credit.Infrastructure.Persistence;

// sp_getapplock locks a name, like in the ledger's idempotency store. Here the owner is the session, not a transaction:
// the lock has to survive the commit that makes the contract pending. If the process dies, the connection drops and
// SQL Server releases it.
internal sealed class SqlLoanLock(CreditDbContext db) : ILoanLock
{
    // Shorter than the 30-second command timeout, so a contract busy for too long is answered with 409, not with a
    // SqlException.
    private const int LockTimeoutMs = 10_000;

    public async Task<IAsyncDisposable> AcquireAsync(string name, CancellationToken ct)
    {
        // Keeps the same connection, which owns the lock, open until the release.
        await db.Database.OpenConnectionAsync(ct);

        int result;

        try
        {
            var results = await db.Database
                .SqlQuery<int>($"""
                    DECLARE @result int;
                    EXEC @result = sp_getapplock @Resource = {name}, @LockMode = 'Exclusive', @LockOwner = 'Session',
                        @LockTimeout = {LockTimeoutMs};
                    SELECT @result AS Value;
                    """)
                .ToListAsync(ct);
            result = results[0];
        }
        catch
        {
            // The lock may have been granted before the failure: a cancellation that arrives just after, for instance.
            await ReleaseIfHeldAsync(db, name);
            throw;
        }

        // Below zero: the lock was not granted (timeout, cancellation or deadlock).
        if (result < 0)
        {
            await db.Database.CloseConnectionAsync();
            throw new ConcurrencyConflictException();
        }

        return new Releaser(db, name);
    }

    // On the same connection, so the pool is kept: a cancelled wait is routine. Only if this fails too is the
    // connection thrown away.
    private static async Task ReleaseIfHeldAsync(CreditDbContext db, string name)
    {
        try
        {
            await db.Database.ExecuteSqlAsync($"""
                IF APPLOCK_MODE('public', {name}, 'Session') <> 'NoLock'
                    EXEC sp_releaseapplock @Resource = {name}, @LockOwner = 'Session';
                """, CancellationToken.None);
        }
        catch
        {
            await DiscardConnectionAsync(db);

            return;
        }

        await db.Database.CloseConnectionAsync();
    }

    // Closing returns the connection to the pool, where it keeps its session and the session's locks, until someone
    // reuses it. After ClearPool the connection is closed for real instead, and SQL Server releases what it held.
    private static async Task DiscardConnectionAsync(CreditDbContext db)
    {
        SqlConnection.ClearPool((SqlConnection)db.Database.GetDbConnection());
        await db.Database.CloseConnectionAsync();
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
            catch
            {
                await DiscardConnectionAsync(db);
                throw;
            }

            await db.Database.CloseConnectionAsync();
        }
    }
}
