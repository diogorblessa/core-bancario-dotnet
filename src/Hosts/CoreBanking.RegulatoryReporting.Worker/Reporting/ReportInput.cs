namespace CoreBanking.RegulatoryReporting.Worker.Reporting;

// What the worker gathered from the API for one reference date, before anything is written.
public sealed record ReportInput(
    DateOnly ReferenceDate,
    bool PeriodClosed,
    decimal LedgerBalance,
    IReadOnlyList<CustomerCreditPosition> Positions);
