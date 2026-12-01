namespace CoreBanking.Ledger.Application.Idempotency;

public interface IIdempotencyStore
{
    // Waits while another transaction holds this key, then holds it until the current transaction ends.
    // Requests with the same key run one at a time, so a later one finds the record of the first.
    Task LockAsync(string key, CancellationToken ct);

    Task<IdempotencyRecord?> FindAsync(string key, CancellationToken ct);

    // Saved by the same IUnitOfWork as the operation, so both commit or neither does.
    void Add(IdempotencyRecord record);
}
