namespace CoreBanking.Credit.Domain;

// Same rule as the ledger's LedgerClock. Repeated here because this module sees only Ledger.Contracts.
public static class CreditClock
{
    private static readonly TimeZoneInfo SaoPaulo = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    public static DateOnly Today(TimeProvider time)
    {
        var nowInSaoPaulo = TimeZoneInfo.ConvertTime(time.GetUtcNow(), SaoPaulo);

        return DateOnly.FromDateTime(nowInSaoPaulo.DateTime);
    }
}
