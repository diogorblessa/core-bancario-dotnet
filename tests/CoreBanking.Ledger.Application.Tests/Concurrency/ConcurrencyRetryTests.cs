using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Application.Concurrency;

namespace CoreBanking.Ledger.Application.Tests.Concurrency;

public class ConcurrencyRetryTests
{
    // The value the API uses.
    private const int MaxAttempts = 3;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Retry_SucceedsOnSecondAttempt()
    {
        var calls = 0;

        var result = await ConcurrencyRetry.ExecuteAsync(
            _ =>
            {
                calls++;
                return calls == 1 ? throw new ConcurrencyConflictException() : Task.FromResult("ok");
            },
            MaxAttempts,
            Ct);

        Assert.Equal("ok", result);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task Retry_ExhaustsAndRethrows()
    {
        var calls = 0;

        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => ConcurrencyRetry.ExecuteAsync<string>(
            _ =>
            {
                calls++;
                throw new ConcurrencyConflictException();
            },
            MaxAttempts,
            Ct));

        Assert.Equal(3, calls);
    }

    [Fact]
    public async Task Retry_DoesNotRetryOtherExceptions()
    {
        var calls = 0;

        await Assert.ThrowsAsync<InvalidOperationException>(() => ConcurrencyRetry.ExecuteAsync<string>(
            _ =>
            {
                calls++;
                throw new InvalidOperationException();
            },
            MaxAttempts,
            Ct));

        Assert.Equal(1, calls);
    }
}
