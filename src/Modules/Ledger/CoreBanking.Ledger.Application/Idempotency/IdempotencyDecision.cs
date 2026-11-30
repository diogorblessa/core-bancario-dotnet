namespace CoreBanking.Ledger.Application.Idempotency;

public enum IdempotencyDecision
{
    Replay,
    Mismatch,
}
