namespace CoreBanking.Ledger.Contracts.Postings;

// How another module posts to the ledger, in the same process but in the ledger's own transaction.
public interface ILedgerPostingService
{
    // Resending the same request with the same key never posts twice, no matter how much later. The key has at most 93
    // characters.
    // Throws LedgerRejectedException when the ledger refuses the request. A key already posted with a different request
    // is not a refusal: it throws InvalidOperationException, a technical failure, because the ledger keeps that entry.
    Task<LedgerPostingResult> PostAsync(LedgerPostingRequest request, string idempotencyKey, CancellationToken ct);
}
