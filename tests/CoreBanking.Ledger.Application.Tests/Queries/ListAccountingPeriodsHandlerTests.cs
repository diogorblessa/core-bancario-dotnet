using CoreBanking.Ledger.Application.Periods;
using CoreBanking.Ledger.Application.Queries;
using CoreBanking.Ledger.Application.Tests.Fakes;
using CoreBanking.Ledger.Domain.Periods;

using Microsoft.Extensions.Time.Testing;

namespace CoreBanking.Ledger.Application.Tests.Queries;

// The fake calendar starts in October 2026.
public class ListAccountingPeriodsHandlerTests
{
    private readonly InMemoryAccountingCalendarRepository _calendar = new();

    [Fact]
    public async Task Handle_ListsFromFirstPeriodToCurrentMonthNewestFirst()
    {
        var view = await ListAtAsync("2027-01-15T12:00:00Z");

        Assert.Equal(["2027-01", "2026-12", "2026-11", "2026-10"], view.Periods.Select(period => period.Period));
    }

    [Fact]
    public async Task Handle_CurrentMonthIsTheOneInSaoPaulo()
    {
        // Already December in UTC, still November 30 in São Paulo.
        var view = await ListAtAsync("2026-12-01T01:30:00Z");

        Assert.Equal("2026-11", view.Periods[0].Period);
    }

    [Fact]
    public async Task Handle_MarksClosedUpToLastClosed()
    {
        Close("2026-10");
        Close("2026-11");

        var view = await ListAtAsync("2027-01-15T12:00:00Z");

        Assert.Equal(
            [
                new AccountingPeriodView("2027-01", IsClosed: false),
                new AccountingPeriodView("2026-12", IsClosed: false),
                new AccountingPeriodView("2026-11", IsClosed: true),
                new AccountingPeriodView("2026-10", IsClosed: true),
            ],
            view.Periods);
        Assert.Equal("2026-12", view.NextToClose);
    }

    [Fact]
    public async Task Handle_NextToCloseHasEnded_WhenEndBeforeToday()
    {
        var view = await ListAtAsync("2026-11-01T12:00:00Z");

        Assert.Equal("2026-10", view.NextToClose);
        Assert.True(view.NextToCloseHasEnded);
    }

    [Fact]
    public async Task Handle_NextToCloseNotEnded_InCurrentMonth()
    {
        // The last day still takes entries, so the month has not ended.
        var view = await ListAtAsync("2026-10-31T12:00:00Z");

        Assert.Equal("2026-10", view.NextToClose);
        Assert.False(view.NextToCloseHasEnded);
    }

    private Task<AccountingCalendarView> ListAtAsync(string now) =>
        new ListAccountingPeriodsHandler(_calendar, new FakeTimeProvider(DateTimeOffset.Parse(now)))
            .HandleAsync(TestContext.Current.CancellationToken);

    private void Close(string period) =>
        _calendar.Calendar.Close(AccountingPeriod.Parse(period), today: new DateOnly(2027, 1, 15));
}
