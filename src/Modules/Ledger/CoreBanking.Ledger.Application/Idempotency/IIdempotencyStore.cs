namespace CoreBanking.Ledger.Application.Idempotency;

public interface IIdempotencyStore
{
    Task<IdempotencyRecord?> FindAsync(string key, CancellationToken ct);

    // Saved by the same IUnitOfWork as the operation, so both commit or neither does.
    void Add(IdempotencyRecord record);
}
