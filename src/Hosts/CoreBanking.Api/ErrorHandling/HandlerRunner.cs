using System.Text.Json;

using CoreBanking.Api.Idempotency;
using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Application.Concurrency;
using CoreBanking.Ledger.Application.Idempotency;
using CoreBanking.Ledger.Domain;
using CoreBanking.Ledger.Infrastructure.Persistence;

using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;

namespace CoreBanking.Api.ErrorHandling;

// Runs a write handler with idempotency and retry on concurrency conflicts. Each attempt gets a new DI scope,
// so a new DbContext reads the current data again and no change from the failed attempt is saved twice.
public sealed class HandlerRunner(IServiceScopeFactory scopes, IOptions<JsonOptions> json, TimeProvider time)
{
    private const int MaxAttempts = 3;

    public Task<IdempotentResponse> RunAsync<THandler, TResult>(
        HttpContext http,
        int successStatus,
        Func<THandler, CancellationToken, Task<TResult>> handle,
        CancellationToken ct)
        where THandler : notnull
    {
        var idempotency = http.Features.GetRequiredFeature<IdempotencyRequest>();

        return ConcurrencyRetry.ExecuteAsync(
            attemptCt => AttemptAsync(idempotency, successStatus, handle, attemptCt), MaxAttempts, ct);
    }

    // For handlers that return nothing, such as closing an account.
    public Task<IdempotentResponse> RunAsync<THandler>(
        HttpContext http, Func<THandler, CancellationToken, Task> handle, CancellationToken ct)
        where THandler : notnull =>
        RunAsync<THandler, object?>(
            http,
            StatusCodes.Status204NoContent,
            async (handler, attemptCt) =>
            {
                await handle(handler, attemptCt);

                return null;
            },
            ct);

    private async Task<IdempotentResponse> AttemptAsync<THandler, TResult>(
        IdempotencyRequest idempotency,
        int successStatus,
        Func<THandler, CancellationToken, Task<TResult>> handle,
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
        await store.LockAsync(idempotency.Key, ct);

        if (await store.FindAsync(idempotency.Key, ct) is { } saved)
        {
            return saved.Evaluate(idempotency.RequestHash) == IdempotencyDecision.Replay
                ? new IdempotentResponse(saved.StatusCode, saved.ResponseBody, Replayed: true)
                : throw new DomainException(
                    "idempotency.key_reuse_mismatch", "Idempotency key was already used with a different request.");
        }

        var result = await handle(services.GetRequiredService<THandler>(), ct);

        // Same options as the API's JSON responses, so the saved text is what the client receives.
        var body = result is null ? string.Empty : JsonSerializer.Serialize(result, json.Value.SerializerOptions);

        // Last line of defense: if a record with this key was saved anyway, the primary key rejects this one,
        // the whole transaction (posting included) is rolled back, and the next attempt replays that record.
        store.Add(IdempotencyRecord.Create(idempotency.Key, idempotency.RequestHash, successStatus, body, time.GetUtcNow()));
        await services.GetRequiredService<IUnitOfWork>().SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return new IdempotentResponse(successStatus, body, Replayed: false);
    }
}
