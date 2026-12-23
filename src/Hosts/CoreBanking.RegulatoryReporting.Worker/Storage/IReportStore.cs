namespace CoreBanking.RegulatoryReporting.Worker.Storage;

// Where the reports go. The scheduled mode asks it whether a month already has one.
public interface IReportStore
{
    Task<bool> ExistsForPeriodAsync(DateOnly referenceDate, CancellationToken ct);
}
