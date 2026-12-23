using CoreBanking.Ledger.Domain;

namespace CoreBanking.Ledger.Application.Idempotency;

public sealed class IdempotencyRecord
{
    public const int MaxKeyLength = 100;

    // Starts every key sent by another module. HTTP clients cannot use it, so they never take a module's key, and the
    // cleanup keeps these records.
    public const string ModuleKeyPrefix = "module:";

    public string Key { get; private set; } = string.Empty;

    public string RequestHash { get; private set; } = string.Empty;

    public int StatusCode { get; private set; }

    public string ResponseBody { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    // Used by EF Core to materialize records from the database.
    private IdempotencyRecord()
    {
    }

    public static IdempotencyRecord Create(
        string key,
        string requestHash,
        int statusCode,
        string responseBody,
        DateTimeOffset createdAt)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length > MaxKeyLength)
        {
            throw new DomainException(
                "idempotency.invalid_key",
                $"Idempotency key must have between 1 and {MaxKeyLength} characters.");
        }

        return new IdempotencyRecord
        {
            Key = key,
            RequestHash = requestHash,
            StatusCode = statusCode,
            ResponseBody = responseBody,
            CreatedAt = createdAt,
        };
    }

    public IdempotencyDecision Evaluate(string requestHash) =>
        requestHash == RequestHash ? IdempotencyDecision.Replay : IdempotencyDecision.Mismatch;
}
