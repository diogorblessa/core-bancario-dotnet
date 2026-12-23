namespace CoreBanking.RegulatoryReporting.Worker.Reporting;

// Same rule as the ledger's LedgerClock. Repeated here because the worker references no module.
public static class ReportingClock
{
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    public static DateOnly Today(TimeProvider time) => DateOnly.FromDateTime(Now(time).DateTime);

    // The current instant with São Paulo's offset (-03:00), as the report's GeneratedAt shows it.
    public static DateTimeOffset Now(TimeProvider time) => TimeZoneInfo.ConvertTime(time.GetUtcNow(), SaoPaulo);
}
