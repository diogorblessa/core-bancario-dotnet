using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Domain.Periods;

namespace CoreBanking.Ledger.Application.Tests.Fakes;

public sealed class InMemoryAccountingCalendarRepository : IAccountingCalendarRepository
{
    // Starts at the earliest month the tests book or close (October 2026).
    public AccountingCalendar Calendar { get; } = AccountingCalendar.StartingAt(AccountingPeriod.Parse("2026-10"));

    public Task<AccountingCalendar> GetAsync(CancellationToken ct) => Task.FromResult(Calendar);

    // No locks in memory: the tests run one handler at a time.
    public Task<AccountingCalendar> GetForUpdateAsync(CancellationToken ct) => Task.FromResult(Calendar);
}
