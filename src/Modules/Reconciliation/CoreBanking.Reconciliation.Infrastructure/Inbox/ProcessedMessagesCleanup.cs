using CoreBanking.Reconciliation.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CoreBanking.Reconciliation.Infrastructure.Inbox;

// Deletes inbox rows older than Retention. A copy of a message delivered after that would be processed again, so the
// retention must be far longer than any redelivery: the relay and the broker resend within minutes, not weeks.
public sealed partial class ProcessedMessagesCleanup(
    IServiceScopeFactory scopes, TimeProvider time, ILogger<ProcessedMessagesCleanup> logger)
    : BackgroundService
{
    public static readonly TimeSpan Retention = TimeSpan.FromDays(30);

    public const int BatchSize = 1000;

    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    // Deletes in batches, so no single DELETE holds locks on a large part of the table. Returns how many were deleted.
    public async Task<int> DeleteExpiredAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ReconciliationDbContext>();
        var cutoff = time.GetUtcNow() - Retention;

        var total = 0;
        int deleted;
        do
        {
            // Deletes the oldest 1000 straight in the database, without loading the rows. Uses
            // IX_ProcessedMessages_ProcessedAt. The OrderBy makes the batch deterministic, so EF Core does not warn.
            deleted = await db.ProcessedMessages
                .Where(m => m.ProcessedAt < cutoff)
                .OrderBy(m => m.ProcessedAt)
                .Take(BatchSize)
                .ExecuteDeleteAsync(ct);
            total += deleted;
        }
        while (deleted == BatchSize);

        return total;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Runs once at startup and then every hour, so a host that restarts often still cleans up.
        using var timer = new PeriodicTimer(Interval, time);
        do
        {
            try
            {
                var deleted = await DeleteExpiredAsync(stoppingToken);
                LogDeleted(logger, deleted);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                // An exception that escapes a BackgroundService stops the host.
                LogCycleFailed(logger, ex);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} expired processed messages")]
    private static partial void LogDeleted(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Processed messages cleanup failed, retrying on the next cycle")]
    private static partial void LogCycleFailed(ILogger logger, Exception exception);
}
