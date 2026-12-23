using CoreBanking.RegulatoryReporting.Worker.Hosting;
using CoreBanking.RegulatoryReporting.Worker.Storage;

namespace CoreBanking.RegulatoryReporting.Tests.Hosting;

public class ScheduledReportServiceTests
{
    private static readonly DateOnly Today = new(2026, 12, 19);

    [Fact]
    public async Task Scheduled_PicksLatestClosedPeriodWithoutReport()
    {
        var handler = ClosedUpTo("2026-10");

        var referenceDate = await ScheduledReportService.FindReferenceDateAsync(
            FakeApiHandler.Client(handler), new FakeReportStore(), Today, TestContext.Current.CancellationToken);

        Assert.Equal(new DateOnly(2026, 10, 31), referenceDate);

        // From the month before the current one, backwards, stopping at the first closed month.
        Assert.Equal(["/periods/2026-11", "/periods/2026-10"], handler.Requests);
    }

    [Fact]
    public async Task Scheduled_LatestClosedPeriodAlreadyReported_DoesNothing()
    {
        // No catch-up of older months: only the latest closed month counts.
        var store = new FakeReportStore(new DateOnly(2026, 10, 31));

        var referenceDate = await ScheduledReportService.FindReferenceDateAsync(
            FakeApiHandler.Client(ClosedUpTo("2026-10")), store, Today, TestContext.Current.CancellationToken);

        Assert.Null(referenceDate);
    }

    [Fact]
    public async Task Scheduled_NoClosedPeriod_DoesNothing()
    {
        var handler = ClosedUpTo(null);

        var referenceDate = await ScheduledReportService.FindReferenceDateAsync(
            FakeApiHandler.Client(handler), new FakeReportStore(), Today, TestContext.Current.CancellationToken);

        Assert.Null(referenceDate);

        // 2026-11 back to 2026-01, the ledger's first period: 11 months.
        Assert.Equal(11, handler.Requests.Count);
        Assert.Equal("/periods/2026-01", handler.Requests[^1]);
    }

    // Periods up to lastClosed (yyyy-MM) are closed; null means none is.
    private static FakeApiHandler ClosedUpTo(string? lastClosed) => new(path =>
    {
        var period = path["/periods/".Length..];

        return new { Period = period, IsClosed = lastClosed is not null && string.CompareOrdinal(period, lastClosed) <= 0 };
    });

    private sealed class FakeReportStore(params DateOnly[] reported) : IReportStore
    {
        public Task<bool> ExistsForPeriodAsync(DateOnly referenceDate, CancellationToken ct) =>
            Task.FromResult(reported.Contains(referenceDate));

        public Task<string> UploadAsync(DateOnly referenceDate, byte[] content, DateTimeOffset generatedAt, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
