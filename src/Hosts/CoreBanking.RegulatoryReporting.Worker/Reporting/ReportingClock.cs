namespace CoreBanking.RegulatoryReporting.Worker.Reporting;

// Same rule as the ledger's LedgerClock. Repeated here because the worker references no module.
public static class ReportingClock
{
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    public static DateOnly Today(TimeProvider time)
    {
        var nowInSaoPaulo = TimeZoneInfo.ConvertTime(time.GetUtcNow(), SaoPaulo);

        return DateOnly.FromDateTime(nowInSaoPaulo.DateTime);
    }
}
