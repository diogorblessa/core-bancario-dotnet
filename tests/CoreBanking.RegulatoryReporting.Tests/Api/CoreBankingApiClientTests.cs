using CoreBanking.RegulatoryReporting.Worker.Reporting;

namespace CoreBanking.RegulatoryReporting.Tests.Api;

public class CoreBankingApiClientTests
{
    private static readonly DateOnly AsOf = new(2026, 10, 31);

    [Fact]
    public async Task GetLoans_ReadsAllPages()
    {
        // A full page (200) asks for the next one; the incomplete page ends the reading.
        var handler = new FakeApiHandler(path => path.Contains("page=1&", StringComparison.Ordinal) ? Loans(200) : Loans(3));

        var loans = await FakeApiHandler.Client(handler).GetLoansAsync(AsOf, TestContext.Current.CancellationToken);

        Assert.Equal(203, loans.Count);
        Assert.Equal(
            ["/loans?asOf=2026-10-31&page=1&pageSize=200", "/loans?asOf=2026-10-31&page=2&pageSize=200"],
            handler.Requests);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task IsPeriodClosed_ReadsIsClosed(bool isClosed)
    {
        var handler = new FakeApiHandler(_ => new { Period = "2026-10", IsClosed = isClosed });

        var closed = await FakeApiHandler.Client(handler).IsPeriodClosedAsync("2026-10", TestContext.Current.CancellationToken);

        Assert.Equal(isClosed, closed);
        Assert.Equal(["/periods/2026-10"], handler.Requests);
    }

    [Fact]
    public async Task GetAccountBalance_ReadsBalance()
    {
        var handler = new FakeApiHandler(_ => new { AccountId = Guid.NewGuid(), AccountCode = "1.6.1", AsOf, Balance = 452626.98m });

        var balance = await FakeApiHandler.Client(handler).GetAccountBalanceAsync("1.6.1", AsOf, TestContext.Current.CancellationToken);

        Assert.Equal(452626.98m, balance);
        Assert.Equal(["/accounts/by-code/1.6.1/balance?asOf=2026-10-31"], handler.Requests);
    }

    private static List<LoanSnapshot> Loans(int count) =>
    [
        .. Enumerable.Range(1, count).Select(n => new LoanSnapshot(
            Guid.NewGuid(), Guid.NewGuid(), $"Customer {n}", "52998224725", 1200m, new DateOnly(2026, 3, 10),
            600m, 300m, 200m, 100m)),
    ];
}
