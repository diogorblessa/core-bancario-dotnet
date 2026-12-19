using CoreBanking.Reconciliation.Application.Abstractions;

namespace CoreBanking.Reconciliation.Application.Tests.Fakes;

// Records the dates asked for. The real lock (sp_getapplock) is covered by the integration tests.
public sealed class FakeReconciliationLock : IReconciliationLock
{
    public List<DateOnly> AcquiredDates { get; } = [];

    public Task AcquireAsync(DateOnly date, CancellationToken ct)
    {
        AcquiredDates.Add(date);
        return Task.CompletedTask;
    }
}
