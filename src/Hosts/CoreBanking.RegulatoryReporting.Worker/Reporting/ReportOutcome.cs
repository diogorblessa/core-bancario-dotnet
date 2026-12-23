namespace CoreBanking.RegulatoryReporting.Worker.Reporting;

// ObjectKey: where the report went in the bucket, when it was sent. Errors: why it was not.
public sealed record ReportOutcome(bool Succeeded, string? ObjectKey, IReadOnlyList<ValidationError> Errors);
