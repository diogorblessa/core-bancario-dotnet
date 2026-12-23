namespace CoreBanking.Credit.Infrastructure;

// The "Credit" configuration section.
public sealed class CreditOptions
{
    // How often the postings left pending are sent again to the ledger.
    public TimeSpan ResendInterval { get; set; } = TimeSpan.FromSeconds(30);
}
