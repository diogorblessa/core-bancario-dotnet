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

        // A period far in the past, so other tests can still book today and yesterday.
        var period = AccountingPeriod.Parse("2000-01");

        await using (var writer = fixture.CreateScope())
        {
            var calendar = await writer.Calendars.GetAsync(ct);
            calendar.Close(period, LedgerClock.Today(TimeProvider.System));
            await writer.UnitOfWork.SaveChangesAsync(ct);
        }

        await using var reader = fixture.CreateScope();
        var stored = await reader.Calendars.GetAsync(ct);

        Assert.Equal(period, stored.LastClosed);
    }
}
