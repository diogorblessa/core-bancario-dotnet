using CoreBanking.Ledger.Application.Idempotency;
using CoreBanking.Ledger.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CoreBanking.Ledger.Infrastructure.Idempotency;

// Deletes idempotency records older than Retention (ADR 0007). A key sent again after that runs the operation again.
// The other modules' keys never expire: they may resend a posting whose response was lost at any later time.
public sealed partial class IdempotencyCleanup(
    IServiceScopeFactory scopes, TimeProvider time, ILogger<IdempotencyCleanup> logger)
    : BackgroundService
{
    public static readonly TimeSpan Retention = TimeSpan.FromDays(7);

    public const int BatchSize = 1000;

    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    // Deletes in batches, so no single DELETE holds locks on a large part of the table. Returns how many were deleted.
    public async Task<int> DeleteExpiredAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LedgerDbContext>();
        var cutoff = time.GetUtcNow() - Retention;

        var total = 0;
        int deleted;
        do
        {
            // Deletes the oldest 1000 straight in the database, without loading the rows. Uses
            // IX_IdempotencyRecords_CreatedAt. The OrderBy makes the batch deterministic, so EF Core does not warn.
            deleted = await db.IdempotencyRecords
                .Where(r => r.CreatedAt < cutoff && !r.Key.StartsWith(IdempotencyRecord.ModuleKeyPrefix))
                .OrderBy(r => r.CreatedAt)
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
                // Same as the outbox relay: an exception that escapes a BackgroundService stops the host.
                LogCycleFailed(logger, ex);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} expired idempotency records")]
    private static partial void LogDeleted(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Idempotency cleanup failed, retrying on the next cycle")]
    private static partial void LogCycleFailed(ILogger logger, Exception exception);
}
