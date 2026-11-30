using CoreBanking.Ledger.Application.Abstractions;

namespace CoreBanking.Ledger.Application.Concurrency;

public static class ConcurrencyRetry
{
    public static async Task<T> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> attempt,
        int maxAttempts,
        CancellationToken ct)
    {
        for (var attemptNumber = 1; ; attemptNumber++)
        {
            try
            {
                return await attempt(ct);
            }
            catch (ConcurrencyConflictException) when (attemptNumber < maxAttempts)
            {
                // Another request changed the same data. The next attempt reads it again.
            }
        }
    }
}
