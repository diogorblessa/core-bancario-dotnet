using CoreBanking.Ledger.Contracts.Periods;

namespace CoreBanking.Credit.Application.Tests.Fakes;

// Every period is open until ClosedThrough is set.
public sealed class FakeAccountingPeriodLookup : IAccountingPeriodLookup
{
    public DateOnly? ClosedThrough { get; set; }

    public Task<bool> IsClosedAsync(DateOnly date, CancellationToken ct) =>
        Task.FromResult(ClosedThrough is { } last && date <= last);
}
