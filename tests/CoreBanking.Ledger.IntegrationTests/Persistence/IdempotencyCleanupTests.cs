using CoreBanking.Ledger.Application.Idempotency;
using CoreBanking.Ledger.Infrastructure.Idempotency;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;

using Microsoft.Extensions.Logging.Abstractions;

namespace CoreBanking.Ledger.IntegrationTests.Persistence;

// Records from other tests are recent, so the cleanup leaves them alone. Each test checks only its own keys.
[Collection(SqlServerCollection.Name)]
public sealed class IdempotencyCleanupTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task ExpiredRecord_IsDeleted()
    {
        var ct = TestContext.Current.CancellationToken;
        var key = await SaveRecordAsync(age: TimeSpan.FromDays(8), ct);

        var deleted = await CreateCleanup().DeleteExpiredAsync(ct);

        Assert.True(deleted >= 1);
        await using var reader = fixture.CreateScope();
        Assert.Null(await reader.Idempotency.FindAsync(key, ct));
    }

    [Fact]
    public async Task RecentRecord_IsKept()
    {
        var ct = TestContext.Current.CancellationToken;
        var key = await SaveRecordAsync(age: TimeSpan.FromDays(1), ct);

        await CreateCleanup().DeleteExpiredAsync(ct);

        await using var reader = fixture.CreateScope();
        Assert.NotNull(await reader.Idempotency.FindAsync(key, ct));
    }

    // A module may resend a posting whose response was lost long ago. Without its record, it would be posted twice.
    [Fact]
    public async Task ExpiredModuleRecord_IsKept()
    {
        var ct = TestContext.Current.CancellationToken;
        var key = await SaveRecordAsync(age: TimeSpan.FromDays(8), ct, keyPrefix: "module:");

        await CreateCleanup().DeleteExpiredAsync(ct);

        await using var reader = fixture.CreateScope();
        Assert.NotNull(await reader.Idempotency.FindAsync(key, ct));
    }

    private IdempotencyCleanup CreateCleanup() =>
        new(fixture.Scopes, TimeProvider.System, NullLogger<IdempotencyCleanup>.Instance);

    private async Task<string> SaveRecordAsync(TimeSpan age, CancellationToken ct, string keyPrefix = "")
    {
        var key = $"{keyPrefix}{Guid.NewGuid()}";
        var createdAt = TimeProvider.System.GetUtcNow() - age;

        await using var scope = fixture.CreateScope();
        scope.Idempotency.Add(IdempotencyRecord.Create(key, "hash", 201, "{}", createdAt));
        await scope.UnitOfWork.SaveChangesAsync(ct);
        return key;
    }
}
