using System.Text.Json;

using CoreBanking.Api.Idempotency;
using CoreBanking.Ledger.Infrastructure.Idempotency;

using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;

namespace CoreBanking.Api.ErrorHandling;

// Adapts a write route to the ledger's IdempotentExecutor, which owns the transaction, the idempotency record and
// the retry on concurrency conflicts. Here only HTTP is handled: the key comes from the request (IdempotencyFilter)
// and the result is serialized with the API's JSON options, so the saved body is what the client receives.
public sealed class HandlerRunner(IdempotentExecutor executor, IOptions<JsonOptions> json)
{
    public async Task<IdempotentResponse> RunAsync<THandler, TResult>(
        HttpContext http,
        int successStatus,
        Func<THandler, CancellationToken, Task<TResult>> handle,
        CancellationToken ct)
        where THandler : notnull
    {
        var idempotency = http.Features.GetRequiredFeature<IdempotencyRequest>();

        var result = await executor.ExecuteAsync(
            idempotency.Key,
            idempotency.RequestHash,
            successStatus,
            handle,
            value => value is null ? string.Empty : JsonSerializer.Serialize(value, json.Value.SerializerOptions),
            ct);

        return new IdempotentResponse(result.StatusCode, result.Body, result.Replayed);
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
}
