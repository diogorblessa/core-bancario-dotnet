using CoreBanking.Ledger.Contracts.Postings;

namespace CoreBanking.Credit.Application.Tests.Fakes;

// Accepts everything, except while there are queued failures: each call consumes one.
public sealed class FakeLedgerPostingService(FakeUnitOfWork unitOfWork) : ILedgerPostingService
{
    private readonly Queue<Exception> _failures = [];

    public List<LedgerCall> Calls { get; } = [];

    public void FailNextWith(params Exception[] failures)
    {
        foreach (var failure in failures)
        {
            _failures.Enqueue(failure);
        }
    }

    public Task<LedgerPostingResult> PostAsync(LedgerPostingRequest request, string idempotencyKey, CancellationToken ct)
    {
        Calls.Add(new LedgerCall(request, idempotencyKey, unitOfWork.SaveChangesCalls));

        return _failures.TryDequeue(out var failure)
            ? Task.FromException<LedgerPostingResult>(failure)
            : Task.FromResult(new LedgerPostingResult(Guid.NewGuid(), Replayed: false));
    }
}

// SavesBefore: how many times the credit module had saved when the ledger was called.
public sealed record LedgerCall(LedgerPostingRequest Request, string Key, int SavesBefore);
