using CoreBanking.Ledger.Application.Idempotency;
using CoreBanking.Ledger.Domain;

namespace CoreBanking.Ledger.Application.Tests.Idempotency;

public class IdempotencyRecordTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 11, 25, 1, 30, 0, TimeSpan.Zero);

    private static IdempotencyRecord Create(string key = "key-001", string requestHash = "hash-a") =>
        IdempotencyRecord.Create(key, requestHash, statusCode: 201, responseBody: "{}", CreatedAt);

    [Fact]
    public void Evaluate_SameHash_Replay()
    {
        var record = Create(requestHash: "hash-a");

        Assert.Equal(IdempotencyDecision.Replay, record.Evaluate("hash-a"));
    }

    [Fact]
    public void Evaluate_DifferentHash_Mismatch()
    {
        var record = Create(requestHash: "hash-a");

        Assert.Equal(IdempotencyDecision.Mismatch, record.Evaluate("hash-b"));
    }

    [Fact]
    public void Create_KeyTooLong_Throws()
    {
        var ex = Assert.Throws<DomainException>(() => Create(key: new string('k', 101)));

        Assert.Equal("idempotency.invalid_key", ex.Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void Create_EmptyKey_Throws(string key)
    {
        var ex = Assert.Throws<DomainException>(() => Create(key: key));

        Assert.Equal("idempotency.invalid_key", ex.Code);
    }
}
