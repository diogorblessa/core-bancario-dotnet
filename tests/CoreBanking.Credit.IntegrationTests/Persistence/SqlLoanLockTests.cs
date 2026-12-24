using System.Data.Common;
using System.Diagnostics;

using CoreBanking.Credit.Application.Abstractions;
using CoreBanking.Credit.Infrastructure.Persistence;
using CoreBanking.Credit.IntegrationTests.Infrastructure;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace CoreBanking.Credit.IntegrationTests.Persistence;

// The lock belongs to the session. A connection that goes back to the pool still holding it blocks the contract until
// someone happens to reuse that connection, so every way out must release it or throw the connection away.
[Collection(CreditCollection.Name)]
public sealed class SqlLoanLockTests(CreditFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Before, the wait ran into the 30-second command timeout: a SqlException, answered as 500, which also stopped the
    // resender's whole cycle.
    [Fact]
    public async Task Acquire_WhileHeldElsewhere_ThrowsConflictBeforeCommandTimeout()
    {
        var name = NewName();
        await using var holder = await OpenProbeAsync();
        Assert.True(await TryGetLockAsync(holder, name, timeoutMs: 0));

        await using var scope = fixture.CreateScope();
        var locks = scope.ServiceProvider.GetRequiredService<ILoanLock>();
        var watch = Stopwatch.StartNew();

        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => locks.AcquireAsync(name, Ct));

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), $"Waited {watch.Elapsed}.");
    }

    // The lock was granted, then something failed before AcquireAsync returned (a cancellation, for instance).
    [Fact]
    public async Task Acquire_FailsAfterLockGranted_DoesNotLeaveItHeld()
    {
        var name = NewName();
        await using var api = fixture.WithCreditInterceptor(new FailingLockCommand("sp_getapplock", name));
        await using var scope = api.Services.CreateAsyncScope();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => scope.ServiceProvider.GetRequiredService<ILoanLock>().AcquireAsync(name, Ct));

        Assert.True(await IsFreeAsync(name));
    }

    [Fact]
    public async Task Release_Fails_DoesNotLeaveItHeld()
    {
        var name = NewName();
        await using var api = fixture.WithCreditInterceptor(new FailingLockCommand("sp_releaseapplock", name));
        await using var scope = api.Services.CreateAsyncScope();
        var held = await scope.ServiceProvider.GetRequiredService<ILoanLock>().AcquireAsync(name, Ct);

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await held.DisposeAsync());

        Assert.True(await IsFreeAsync(name));
    }

    // A client that gives up while waiting is routine. Before, the cancellation cleared the whole pool, which the
    // credit module shares with the ledger: every connection in use was thrown away when it closed.
    [Fact]
    public async Task Acquire_Cancelled_KeepsTheOtherPooledConnections()
    {
        var name = NewName();
        await using var holder = await OpenProbeAsync();
        Assert.True(await TryGetLockAsync(holder, name, timeoutMs: 0));

        await using var scope = fixture.CreateScope();
        var connectionString = scope.ServiceProvider.GetRequiredService<CreditDbContext>().Database.GetConnectionString();
        // Same pool as the lock's connection, in use by another request while the wait is cancelled.
        await using var other = new SqlConnection(connectionString);
        await other.OpenAsync(Ct);
        var session = await SessionAsync(other);

        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        await Assert.ThrowsAnyAsync<Exception>(
            () => scope.ServiceProvider.GetRequiredService<ILoanLock>().AcquireAsync(name, cancel.Token));
        await other.CloseAsync();

        // Back in the pool, its session stays open. Thrown away, the session ends.
        await Task.Delay(500, Ct);
        Assert.True(await SessionExistsAsync(holder, session));
    }

    private static string NewName() => $"loan-lock-test:{Guid.NewGuid()}";

    private static async Task<(int Id, DateTime ConnectTime)> SessionAsync(SqlConnection connection)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT session_id, connect_time FROM sys.dm_exec_connections WHERE session_id = @@SPID";
        await using var reader = await command.ExecuteReaderAsync(Ct);
        await reader.ReadAsync(Ct);

        return (reader.GetInt32(0), reader.GetDateTime(1));
    }

    private static async Task<bool> SessionExistsAsync(SqlConnection connection, (int Id, DateTime ConnectTime) session)
    {
        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT COUNT(*) FROM sys.dm_exec_connections WHERE session_id = @id AND connect_time = @connectTime";
        command.Parameters.AddWithValue("@id", session.Id);
        command.Parameters.AddWithValue("@connectTime", session.ConnectTime);

        return (int)(await command.ExecuteScalarAsync(Ct))! == 1;
    }

    private async Task<bool> IsFreeAsync(string name)
    {
        await using var probe = await OpenProbeAsync();

        // A short wait: the server releases a discarded connection's locks as its session ends.
        return await TryGetLockAsync(probe, name, timeoutMs: 2000);
    }

    // Without pooling, so closing it ends the session and releases its locks. It never shares a connection with the API.
    private async Task<SqlConnection> OpenProbeAsync()
    {
        await using var scope = fixture.CreateScope();
        var connectionString = scope.ServiceProvider.GetRequiredService<CreditDbContext>().Database.GetConnectionString();
        var connection = new SqlConnection(new SqlConnectionStringBuilder(connectionString) { Pooling = false }.ConnectionString);
        await connection.OpenAsync(Ct);

        return connection;
    }

    private static async Task<bool> TryGetLockAsync(SqlConnection connection, string name, int timeoutMs)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            DECLARE @result int;
            EXEC @result = sp_getapplock @Resource = @name, @LockMode = 'Exclusive', @LockOwner = 'Session', @LockTimeout = @timeout;
            SELECT @result;
            """;
        command.Parameters.AddWithValue("@name", name);
        command.Parameters.AddWithValue("@timeout", timeoutMs);

        return (int)(await command.ExecuteScalarAsync(Ct))! >= 0;
    }

    // Fails the lock command for one name only: the resender of this API instance takes other locks meanwhile.
    // sp_getapplock fails after the server ran it (lock granted); sp_releaseapplock fails before (lock still held).
    private sealed class FailingLockCommand(string procedure, string name) : DbCommandInterceptor
    {
        public override async ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command, CommandExecutedEventData eventData, DbDataReader result, CancellationToken ct = default)
        {
            if (Matches(command))
            {
                await result.DisposeAsync();
                throw new InvalidOperationException("Simulated failure after the lock was granted.");
            }

            return result;
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken ct = default) =>
            Matches(command)
                ? throw new InvalidOperationException("Simulated failure before the release.")
                : ValueTask.FromResult(result);

        private bool Matches(DbCommand command) =>
            command.CommandText.Contains(procedure, StringComparison.Ordinal)
            && command.Parameters.Cast<DbParameter>().Any(p => Equals(p.Value, name));
    }
}
