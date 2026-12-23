using CoreBanking.Credit.Application.Abstractions;

namespace CoreBanking.Credit.Application.Tests.Fakes;

// These tests run one operation at a time. The real lock is tested against SQL Server.
public sealed class FakeLoanLock : ILoanLock, IAsyncDisposable
{
    public Task<IAsyncDisposable> AcquireAsync(string name, CancellationToken ct) =>
        Task.FromResult<IAsyncDisposable>(this);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
