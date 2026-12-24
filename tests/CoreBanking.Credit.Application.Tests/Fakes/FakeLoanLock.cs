using CoreBanking.Credit.Application.Abstractions;

namespace CoreBanking.Credit.Application.Tests.Fakes;

// These tests run one operation at a time. The real lock is tested against SQL Server.
public sealed class FakeLoanLock : ILoanLock, IAsyncDisposable
{
    // A lock held elsewhere for longer than the wait: acquiring it fails as SqlLoanLock does.
    public string? BusyName { get; set; }

    public Task<IAsyncDisposable> AcquireAsync(string name, CancellationToken ct) =>
        name == BusyName
            ? Task.FromException<IAsyncDisposable>(new ConcurrencyConflictException())
            : Task.FromResult<IAsyncDisposable>(this);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
