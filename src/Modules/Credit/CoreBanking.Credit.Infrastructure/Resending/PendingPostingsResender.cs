using CoreBanking.Credit.Application.Loans;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CoreBanking.Credit.Infrastructure.Resending;

// Runs ResendPendingPostingsHandler every ResendInterval, so nothing stays pending after a technical failure.
public sealed partial class PendingPostingsResender(
    IServiceScopeFactory scopes, IOptions<CreditOptions> options, TimeProvider time, ILogger<PendingPostingsResender> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // A slow cycle delays the next tick; cycles never overlap.
        using var timer = new PeriodicTimer(options.Value.ResendInterval, time);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                // A new scope per cycle, because the DbContext is scoped.
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<ResendPendingPostingsHandler>().HandleAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                // Same as the outbox relay: an exception that escapes a BackgroundService stops the host.
                LogCycleFailed(logger, ex);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Resend of pending postings failed, retrying on the next cycle")]
    private static partial void LogCycleFailed(ILogger logger, Exception exception);
}
