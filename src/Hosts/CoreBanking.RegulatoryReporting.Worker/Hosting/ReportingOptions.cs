namespace CoreBanking.RegulatoryReporting.Worker.Hosting;

public sealed class ReportingOptions
{
    public const string Section = "Reporting";

    // Time between two cycles of the scheduled mode. The first cycle runs at startup.
    public TimeSpan Interval { get; set; } = TimeSpan.FromHours(24);

    // Who sends the report, in the header's InstitutionCode.
    public string InstitutionCode { get; set; } = string.Empty;
}
