using CoreBanking.Ledger.Application.Periods;
using CoreBanking.Ledger.Domain;
using CoreBanking.Ledger.Domain.Periods;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;

namespace CoreBanking.Ledger.IntegrationTests.Persistence;

[Collection(SqlServerCollection.Name)]
public sealed class AccountingCalendarPersistenceTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task ClosedPeriod_IsReadBackAsSamePeriod()
    {
        var ct = TestContext.Current.CancellationToken;

        AccountingPeriod period;

        await using (var writer = fixture.CreateScope())
        {
            period = await writer.NextPeriodToCloseAsync(ct);
            var calendar = await writer.Calendars.GetAsync(ct);
            calendar.Close(period, LedgerClock.Today(TimeProvider.System));
            await writer.UnitOfWork.SaveChangesAsync(ct);
        }

        await using var reader = fixture.CreateScope();
        var stored = await reader.Calendars.GetAsync(ct);

        Assert.Equal(period, stored.LastClosed);
    }

    // A posting reads the calendar and saves its entry later. If the period is closed in between, the posting
    // must not be saved into it: either the close waits for the posting, or the posting fails.
    [Fact]
    public async Task PostingWhileClosingPeriod_NeverBooksIntoClosedPeriod()
    {
        var ct = TestContext.Current.CancellationToken;
        Guid accountId;
        AccountingPeriod period;
        await using (var setup = fixture.CreateScope())
        {
            accountId = (await setup.CreateCustomerAsync(ct)).AccountId;
            period = await setup.NextPeriodToCloseAsync(ct);
        }

        await using var posting = fixture.CreateScope();
        await using var transaction = await posting.Db.Database.BeginTransactionAsync(ct);
        // The posting has read the calendar: the period is still open. The DbContext keeps this instance, so the
        // workflow below sees the same calendar, as if it had paused right after its own read.
        await posting.Calendars.GetAsync(ct);

        var closing = CloseAsync(period, ct);
        await Task.WhenAny(closing, Task.Delay(TimeSpan.FromSeconds(2), ct));
        var closedFirst = closing.IsCompleted;

        var postingError = await Record.ExceptionAsync(async () =>
        {
            await posting.DepositAsync(accountId, 10m, period.StartDate, ct);
            await transaction.CommitAsync(ct);
        });
        await closing;

        Assert.False(closedFirst && postingError is null, $"Entry booked into {period} after it was closed.");
    }

    // The second close waits for the first instead of reading the same open calendar: with two shared locks,
    // each close would wait for the other to write (deadlock 1205, a 500 in the API).
    [Fact]
    public async Task ParallelCloseSamePeriod_SecondWaitsAndFindsItClosed()
    {
        var ct = TestContext.Current.CancellationToken;
        AccountingPeriod period;
        await using (var setup = fixture.CreateScope())
        {
            period = await setup.NextPeriodToCloseAsync(ct);
        }

        await using var first = fixture.CreateScope();
        await using var transaction = await first.Db.Database.BeginTransactionAsync(ct);
        var calendar = await first.Calendars.GetForUpdateAsync(ct);

        var second = CloseAsync(period, ct);
        await Task.WhenAny(second, Task.Delay(TimeSpan.FromSeconds(1), ct));

        calendar.Close(period, LedgerClock.Today(TimeProvider.System));
        await first.UnitOfWork.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        var error = await Assert.ThrowsAsync<DomainException>(() => second);
        Assert.Equal("period.already_closed", error.Code);
    }

    // Like the API: the handler runs inside its own transaction.
    private async Task CloseAsync(AccountingPeriod period, CancellationToken ct)
    {
        await using var scope = fixture.CreateScope();
        await using var transaction = await scope.Db.Database.BeginTransactionAsync(ct);
        await new CloseAccountingPeriodHandler(scope.Calendars, scope.UnitOfWork, TimeProvider.System)
            .HandleAsync(new CloseAccountingPeriodCommand(period.ToString()), ct);
        await transaction.CommitAsync(ct);
    }
}
