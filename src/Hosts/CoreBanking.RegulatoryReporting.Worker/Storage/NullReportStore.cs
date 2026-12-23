namespace CoreBanking.RegulatoryReporting.Worker.Storage;

// Until the S3 store exists, no month has a report.
public sealed class NullReportStore : IReportStore
{
    public Task<bool> ExistsForPeriodAsync(DateOnly referenceDate, CancellationToken ct) => Task.FromResult(false);
}
