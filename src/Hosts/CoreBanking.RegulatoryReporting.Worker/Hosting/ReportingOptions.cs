namespace CoreBanking.RegulatoryReporting.Worker.Hosting;

public sealed class ReportingOptions
{
    public const string Section = "Reporting";

    // Time between two cycles of the scheduled mode. The first cycle runs at startup.
    public TimeSpan Interval { get; set; } = TimeSpan.FromHours(24);
}
