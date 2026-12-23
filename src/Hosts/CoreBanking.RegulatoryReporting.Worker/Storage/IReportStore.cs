namespace CoreBanking.RegulatoryReporting.Worker.Storage;

// Where the reports go. The scheduled mode asks it whether a month already has one.
public interface IReportStore
{
    // Stores one report and returns its key. A report never replaces another.
    Task<string> UploadAsync(DateOnly referenceDate, byte[] content, DateTimeOffset generatedAt, CancellationToken ct);

    Task<bool> ExistsForPeriodAsync(DateOnly referenceDate, CancellationToken ct);
}
