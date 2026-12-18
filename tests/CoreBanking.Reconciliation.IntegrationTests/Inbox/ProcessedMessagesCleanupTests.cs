using CoreBanking.Reconciliation.Infrastructure.Inbox;
using CoreBanking.Reconciliation.Infrastructure.Persistence;
using CoreBanking.Reconciliation.IntegrationTests.Infrastructure;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace CoreBanking.Reconciliation.IntegrationTests.Inbox;

// Messages from other tests are recent, so the cleanup leaves them alone. Each test checks only its own ids.
[Collection(ReconciliationCollection.Name)]
public sealed class ProcessedMessagesCleanupTests(ReconciliationFixture fixture)
{
    [Fact]
    public async Task ExpiredProcessedMessage_IsDeleted()
    {
        var ct = TestContext.Current.CancellationToken;
        var messageId = await SaveAsync(age: TimeSpan.FromDays(31), ct);

        var deleted = await CreateCleanup().DeleteExpiredAsync(ct);

        Assert.True(deleted >= 1);
        Assert.False(await ExistsAsync(messageId, ct));
    }

    [Fact]
    public async Task RecentProcessedMessage_IsKept()
    {
        var ct = TestContext.Current.CancellationToken;
        var messageId = await SaveAsync(age: TimeSpan.FromDays(1), ct);

        await CreateCleanup().DeleteExpiredAsync(ct);

        Assert.True(await ExistsAsync(messageId, ct));
    }

    private ProcessedMessagesCleanup CreateCleanup() =>
        new(fixture.Scopes, TimeProvider.System, NullLogger<ProcessedMessagesCleanup>.Instance);

    private async Task<Guid> SaveAsync(TimeSpan age, CancellationToken ct)
    {
        var messageId = Guid.NewGuid();
        await using var scope = fixture.Scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ReconciliationDbContext>();
        db.ProcessedMessages.Add(new ProcessedMessage(messageId, TimeProvider.System.GetUtcNow() - age));
        await db.SaveChangesAsync(ct);
        return messageId;
    }

    private async Task<bool> ExistsAsync(Guid messageId, CancellationToken ct)
    {
        await using var scope = fixture.Scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ReconciliationDbContext>();
        return await db.ProcessedMessages.AnyAsync(m => m.MessageId == messageId, ct);
    }
}
