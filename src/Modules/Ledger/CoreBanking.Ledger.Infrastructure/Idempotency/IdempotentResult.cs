namespace CoreBanking.Ledger.Infrastructure.Idempotency;

// The result of an operation as saved with its key. The first run and every replay return the same body.
public sealed record IdempotentResult(int StatusCode, string Body, bool Replayed);
