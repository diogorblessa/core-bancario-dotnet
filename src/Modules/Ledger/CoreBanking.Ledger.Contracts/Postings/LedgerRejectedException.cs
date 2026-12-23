namespace CoreBanking.Ledger.Contracts.Postings;

// The ledger refused the request by a business rule: sending it again unchanged gets the same answer.
// Any other exception is a technical failure, and the caller may resend with the same key.
public sealed class LedgerRejectedException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
