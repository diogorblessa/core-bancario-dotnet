using CoreBanking.Ledger.Contracts.Periods;
using CoreBanking.Ledger.Domain;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;

using Microsoft.Extensions.DependencyInjection;

namespace CoreBanking.Ledger.IntegrationTests.Periods;

[Collection(SqlServerCollection.Name)]
public sealed class AccountingPeriodLookupTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task PeriodLookup_LastDayOfClosedPeriodIsClosed_NextDayIsOpen()
    {
        var ct = TestContext.Current.CancellationToken;
        DateOnly lastClosedDay;

        await using (var setup = fixture.CreateScope())
        {
            var period = await setup.NextPeriodToCloseAsync(ct);
            (await setup.Calendars.GetAsync(ct)).Close(period, LedgerClock.Today(TimeProvider.System));
            await setup.UnitOfWork.SaveChangesAsync(ct);
            lastClosedDay = period.EndDate;
        }

        await using var scope = fixture.Scopes.CreateAsyncScope();
        var lookup = scope.ServiceProvider.GetRequiredService<IAccountingPeriodLookup>();

        Assert.True(await lookup.IsClosedAsync(lastClosedDay, ct));
        Assert.False(await lookup.IsClosedAsync(lastClosedDay.AddDays(1), ct));
    }
}
