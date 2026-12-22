using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Application.Concurrency;
using CoreBanking.Ledger.Application.Idempotency;
using CoreBanking.Ledger.Domain;
using CoreBanking.Ledger.Infrastructure.Persistence;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CoreBanking.Ledger.Infrastructure.Idempotency;

// Runs a write with an idempotency key, in one transaction, retrying on concurrency conflicts. The HTTP API and
// the other modules' in-process calls both go through it, so a resend with the same key never runs twice.
// Each attempt gets a new DI scope, so a new DbContext reads the current data again and no change from the
// failed attempt is saved twice.
public sealed partial class IdempotentExecutor(
    IServiceScopeFactory scopes, TimeProvider time, ILogger<IdempotentExecutor> logger)
{
    private const int MaxAttempts = 3;

    // requestHash identifies the request: the same key with another hash is a mismatch, not a replay.
    // serialize turns the handler's result into the body saved with the key and returned on every replay.
    public async Task<IdempotentResult> ExecuteAsync<THandler, TResult>(
        string key,
        string requestHash,
        int successStatus,
        Func<THandler, CancellationToken, Task<TResult>> handle,
        Func<TResult, string> serialize,
        CancellationToken ct)
        where THandler : notnull
    {
        // Every log written during the operation, the handler's included, carries the key.
        using var keyScope = logger.BeginScope(new Dictionary<string, object> { ["IdempotencyKey"] = key });

        return await ConcurrencyRetry.ExecuteAsync(
            async attemptCt =>
            {
                try
                {
                    return await AttemptAsync(key, requestHash, successStatus, handle, serialize, attemptCt);
                }
                catch (ConcurrencyConflictException)
                {
                    LogConflict(logger);
                    throw;
                }
            },
            MaxAttempts,
            ct);
    }

    private async Task<IdempotentResult> AttemptAsync<THandler, TResult>(
        string key,
        string requestHash,
        int successStatus,
        Func<THandler, CancellationToken, Task<TResult>> handle,
        Func<TResult, string> serialize,
        CancellationToken ct)
        where THandler : notnull
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var store = services.GetRequiredService<IIdempotencyStore>();

        // The handler's SaveChanges and the idempotency record are committed together. Leaving without
        // CommitAsync (an exception or a replay) rolls everything back.
        await using var transaction = await services.GetRequiredService<LedgerDbContext>().Database.BeginTransactionAsync(ct);

        // A copy of this request that is still running holds the key: wait for it, then replay its response.
        // Without this, the copy's effects make the handler fail first (for example, account already closed).
        await store.LockAsync(key, ct);

        if (await store.FindAsync(key, ct) is { } saved)
        {
            if (saved.Evaluate(requestHash) != IdempotencyDecision.Replay)
            {
                throw new DomainException(
                    "idempotency.key_reuse_mismatch", "Idempotency key was already used with a different request.");
            }

            LogReplayed(logger, saved.StatusCode);

            return new IdempotentResult(saved.StatusCode, saved.ResponseBody, Replayed: true);
        }

        var body = serialize(await handle(services.GetRequiredService<THandler>(), ct));

        // Last line of defense: if a record with this key was saved anyway, the primary key rejects this one,
        // the whole transaction (posting included) is rolled back, and the next attempt replays that record.
        store.Add(IdempotencyRecord.Create(key, requestHash, successStatus, body, time.GetUtcNow()));
        await services.GetRequiredService<IUnitOfWork>().SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        LogCommitted(logger, successStatus);

        return new IdempotentResult(successStatus, body, Replayed: false);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Operation committed with status {StatusCode}")]
    private static partial void LogCommitted(ILogger logger, int statusCode);

    [LoggerMessage(Level = LogLevel.Information, Message = "Replayed the response saved with status {StatusCode}")]
    private static partial void LogReplayed(ILogger logger, int statusCode);

    // Rolled back; retried while attempts remain, then the caller gets the ConcurrencyConflictException.
    [LoggerMessage(Level = LogLevel.Warning, Message = "Concurrency conflict, attempt rolled back")]
    private static partial void LogConflict(ILogger logger);
}
