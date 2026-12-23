using CoreBanking.Ledger.Contracts.Postings;

namespace CoreBanking.Credit.IntegrationTests.Flow;

// The real ledger service, with test code around each call.
public sealed class InterceptedLedger(
    ILedgerPostingService inner, Func<Func<Task<LedgerPostingResult>>, Task<LedgerPostingResult>> intercept)
    : ILedgerPostingService
{
    public Task<LedgerPostingResult> PostAsync(LedgerPostingRequest request, string idempotencyKey, CancellationToken ct) =>
        intercept(() => inner.PostAsync(request, idempotencyKey, ct));
}
