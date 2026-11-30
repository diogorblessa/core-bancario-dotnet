using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Application.Idempotency;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;

namespace CoreBanking.Ledger.IntegrationTests.Persistence;

[Collection(SqlServerCollection.Name)]
public sealed class IdempotencyPersistenceTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task SameKeySavedTwice_ThrowsConcurrencyConflict_AndKeepsFirstRecord()
    {
        var ct = TestContext.Current.CancellationToken;
        var key = Guid.NewGuid().ToString();
        var createdAt = new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

        // The retry turns this conflict into a re-read, which finds the first record and replays it.
        await using var first = fixture.CreateScope();
        await using var second = fixture.CreateScope();
        first.Idempotency.Add(IdempotencyRecord.Create(key, "hash-a", 201, """{"id":1}""", createdAt));
        second.Idempotency.Add(IdempotencyRecord.Create(key, "hash-b", 201, """{"id":2}""", createdAt));

        await first.UnitOfWork.SaveChangesAsync(ct);
        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => second.UnitOfWork.SaveChangesAsync(ct));

        await using var reader = fixture.CreateScope();
        var stored = await reader.Idempotency.FindAsync(key, ct);
        Assert.NotNull(stored);
        Assert.Equal("hash-a", stored.RequestHash);
        Assert.Equal("""{"id":1}""", stored.ResponseBody);
        Assert.Equal(createdAt, stored.CreatedAt);
    }
}
