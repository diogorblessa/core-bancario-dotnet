namespace CoreBanking.RegulatoryReporting.Worker.Reporting;

// What the report says about itself: which month-end it describes, who sends it and when it was generated.
public sealed record ReportHeader(DateOnly ReferenceDate, string InstitutionCode, DateTimeOffset GeneratedAt);
