namespace CoreBanking.Api.Reports;

// Sha256 is null for a file stored without the metadata.
public sealed record ReportView(string ReferenceMonth, string FileName, DateTimeOffset GeneratedAt, long Size, string? Sha256);
