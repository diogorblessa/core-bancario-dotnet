namespace CoreBanking.Ledger.Contracts.Postings;

// How another module posts to the ledger, in the same process but in the ledger's own transaction.
public interface ILedgerPostingService
{
    // Resending the same request with the same key never posts twice, no matter how much later. The key has at most 93
    // characters.
    // Throws LedgerRejectedException when the ledger refuses the request.
    Task<LedgerPostingResult> PostAsync(LedgerPostingRequest request, string idempotencyKey, CancellationToken ct);
}
