using CoreBanking.Ledger.Application.Concurrency;

namespace CoreBanking.Api.ErrorHandling;

// Runs a write handler with retry on concurrency conflicts. Each attempt gets a new DI scope, so a new
// DbContext reads the current balance again and no change from the failed attempt is saved twice.
public sealed class HandlerRunner(IServiceScopeFactory scopes)
{
    private const int MaxAttempts = 3;

    public Task<TResult> RunAsync<THandler, TResult>(
        Func<THandler, CancellationToken, Task<TResult>> handle,
        CancellationToken ct)
        where THandler : notnull =>
        ConcurrencyRetry.ExecuteAsync(
            async attemptCt =>
            {
                await using var scope = scopes.CreateAsyncScope();
                var handler = scope.ServiceProvider.GetRequiredService<THandler>();

                return await handle(handler, attemptCt);
            },
            MaxAttempts,
            ct);

    // For handlers that return nothing, such as closing an account.
    public Task RunAsync<THandler>(Func<THandler, CancellationToken, Task> handle, CancellationToken ct)
        where THandler : notnull =>
        RunAsync<THandler, bool>(
            async (handler, attemptCt) =>
            {
                await handle(handler, attemptCt);

                return true;
            },
            ct);
}
