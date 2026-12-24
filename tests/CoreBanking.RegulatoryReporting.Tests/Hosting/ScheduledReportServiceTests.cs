using CoreBanking.RegulatoryReporting.Worker.Hosting;
using CoreBanking.RegulatoryReporting.Worker.Reporting;
using CoreBanking.RegulatoryReporting.Worker.Storage;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CoreBanking.RegulatoryReporting.Tests.Hosting;

public class ScheduledReportServiceTests
{
    private static readonly DateOnly Today = new(2026, 12, 19);

    // Before, only the latest closed month was tried: with it failing, an older month without a report was never
    // generated.
    [Fact]
    public async Task Scheduled_ReturnsEveryClosedMonthWithoutReport_OldestFirst()
    {
        var handler = ClosedUpTo("2026-04");
        var store = new FakeReportStore(new DateOnly(2026, 2, 28));

        var referenceDates = await ScheduledReportService.FindReferenceDatesAsync(
            FakeApiHandler.Client(handler), store, Today, TestContext.Current.CancellationToken);

        Assert.Equal([new(2026, 1, 31), new(2026, 3, 31), new(2026, 4, 30)], referenceDates);

        // From the month before the current one, backwards, stopping at the first closed month: the ledger closes
        // months in order, so every month before it is closed too.
        Assert.Equal("/periods/2026-11", handler.Requests[0]);
        Assert.Equal("/periods/2026-04", handler.Requests[^1]);
        Assert.Equal(8, handler.Requests.Count);
    }

    [Fact]
    public async Task Scheduled_EveryClosedMonthReported_ReturnsNone()
    {
        var store = new FakeReportStore(new DateOnly(2026, 1, 31), new DateOnly(2026, 2, 28));

        var referenceDates = await ScheduledReportService.FindReferenceDatesAsync(
            FakeApiHandler.Client(ClosedUpTo("2026-02")), store, Today, TestContext.Current.CancellationToken);

        Assert.Empty(referenceDates);
    }

    [Fact]
    public async Task Scheduled_NoClosedPeriod_ReturnsNone()
    {
        var handler = ClosedUpTo(null);

        var referenceDates = await ScheduledReportService.FindReferenceDatesAsync(
            FakeApiHandler.Client(handler), new FakeReportStore(), Today, TestContext.Current.CancellationToken);

        Assert.Empty(referenceDates);

        // 2026-11 back to 2026-01, the ledger's first period: 11 months.
        Assert.Equal(11, handler.Requests.Count);
        Assert.Equal("/periods/2026-01", handler.Requests[^1]);
    }

    // January fails (the API throws while reading its loans); February and March must still be uploaded in the same
    // cycle, oldest first.
    [Fact]
    public async Task Cycle_OneMonthFails_TheNextIsStillReported()
    {
        var api = FakeApiHandler.Client(new FakeApiHandler(path => path switch
        {
            _ when path.StartsWith("/periods/", StringComparison.Ordinal) => new
            {
                Period = path["/periods/".Length..],
                IsClosed = string.CompareOrdinal(path["/periods/".Length..], "2026-03") <= 0,
            },
            _ when path.Contains("asOf=2026-01-31", StringComparison.Ordinal) => throw new HttpRequestException("Simulated failure."),
            _ when path.StartsWith("/loans", StringComparison.Ordinal) => new[]
            {
                new LoanSnapshot(
                    Guid.NewGuid(), Guid.NewGuid(), "Ana", "52998224725", 100.00m, new(2026, 1, 10), 100.00m, 100.00m, 0m, 0m),
            },
            _ => new { Balance = 100.00m },
        }));
        var store = new FakeReportStore { LastMonth = new DateOnly(2026, 3, 31) };
        await using var services = new ServiceCollection()
            .AddSingleton(api)
            .AddSingleton<IReportStore>(store)
            .AddSingleton(Options.Create(new ReportingOptions { InstitutionCode = "99999999" }))
            .AddSingleton(TimeProvider.System)
            .AddLogging()
            .AddSingleton<ReportJob>()
            .BuildServiceProvider();
        var service = new ScheduledReportService(
            services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new ReportingOptions { Interval = TimeSpan.FromHours(24) }),
            TimeProvider.System,
            NullLogger<ScheduledReportService>.Instance);

        await service.StartAsync(TestContext.Current.CancellationToken);
        await store.LastMonthUploaded.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        await service.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal([new(2026, 2, 28), new(2026, 3, 31)], store.Uploaded);
    }

    // Periods up to lastClosed (yyyy-MM) are closed; null means none is.
    private static FakeApiHandler ClosedUpTo(string? lastClosed) => new(path =>
    {
        var period = path["/periods/".Length..];

        return new { Period = period, IsClosed = lastClosed is not null && string.CompareOrdinal(period, lastClosed) <= 0 };
    });

    private sealed class FakeReportStore(params DateOnly[] reported) : IReportStore
    {
        public List<DateOnly> Uploaded { get; } = [];

        public DateOnly? LastMonth { get; init; }

        public TaskCompletionSource LastMonthUploaded { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<bool> ExistsForPeriodAsync(DateOnly referenceDate, CancellationToken ct) =>
            Task.FromResult(reported.Contains(referenceDate));

        public Task<string> UploadAsync(DateOnly referenceDate, byte[] content, DateTimeOffset generatedAt, CancellationToken ct)
        {
            Uploaded.Add(referenceDate);

            if (referenceDate == LastMonth)
            {
                LastMonthUploaded.TrySetResult();
            }

            return Task.FromResult($"credit-position/{referenceDate:yyyy-MM}/test.xml");
        }
    }
}
