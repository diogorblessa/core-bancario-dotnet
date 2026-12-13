using System.Text;

using CoreBanking.Ledger.Contracts.Events;
using CoreBanking.Ledger.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using RabbitMQ.Client;

namespace CoreBanking.Ledger.Infrastructure.Outbox;

// Publishes the outbox to RabbitMQ at least once: a message is marked processed only after the broker confirms it,
// so a crash between the two publishes it again. Consumers deduplicate by MessageId, which is the outbox Id.
public sealed partial class OutboxRelay(
    IServiceScopeFactory scopes, IConfiguration configuration, TimeProvider time, ILogger<OutboxRelay> logger)
    : BackgroundService, IAsyncDisposable
{
    public const int BatchSize = 100;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    // Created on first use and kept between cycles. Dropped after any failure; the next cycle connects again.
    private IConnection? _connection;

    private IChannel? _channel;

    // One cycle: publishes up to BatchSize pending messages in Sequence order and returns how many the broker confirmed.
    public async Task<int> PublishPendingAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LedgerDbContext>();
        var pending = await db.OutboxMessages
            .Where(m => m.ProcessedAt == null)
            .OrderBy(m => m.Sequence)
            .Take(BatchSize)
            .ToListAsync(ct);

        if (pending.Count == 0)
        {
            return 0;
        }

        var published = 0;
        try
        {
            var channel = await GetChannelAsync(ct);
            foreach (var message in pending)
            {
                var properties = new BasicProperties
                {
                    MessageId = message.Id.ToString(),
                    Type = message.Type,
                    ContentType = "application/json",
                    DeliveryMode = DeliveryModes.Persistent,
                };

                // Returns after the broker's confirm. Throws on a nack and, with mandatory, when no queue is bound.
                await channel.BasicPublishAsync(
                    LedgerEvents.Exchange,
                    LedgerEvents.JournalEntryPostedRoutingKey,
                    mandatory: true,
                    properties,
                    Encoding.UTF8.GetBytes(message.Payload),
                    ct);
                message.MarkProcessed(time.GetUtcNow());
                published++;
            }
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            // Stops at the first failure, so no later message overtakes it. The confirmed ones are still saved below.
            var failed = pending[published];
            failed.RecordFailure(ex.Message);
            LogPublishFailed(logger, ex, failed.Id, failed.Attempts);
            await CloseConnectionAsync();
        }

        await db.SaveChangesAsync(ct);
        return published;
    }

    public async ValueTask DisposeAsync()
    {
        await CloseConnectionAsync();
        Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // A slow cycle delays the next tick; cycles never overlap.
        using var timer = new PeriodicTimer(Interval, time);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await PublishPendingAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                // An exception that escapes a BackgroundService stops the whole host, so the API would go down with
                // the database or the broker. The next tick tries again.
                LogCycleFailed(logger, ex);
            }
        }
    }

    private async Task<IChannel> GetChannelAsync(CancellationToken ct)
    {
        if (_channel is { IsOpen: true })
        {
            return _channel;
        }

        await CloseConnectionAsync();

        // Read here and not at registration, like the ledger connection string, so tests can replace it.
        var factory = new ConnectionFactory
        {
            Uri = new Uri(configuration.GetConnectionString("RabbitMq")
                ?? throw new InvalidOperationException("Connection string 'ConnectionStrings:RabbitMq' is missing.")),

            // Reconnects a connection that dropped. It does not cover the first connection, hence the retry per cycle.
            AutomaticRecoveryEnabled = true,

            // Shown in the management UI's connection list.
            ClientProvidedName = "ledger-outbox-relay",
        };

        _connection = await factory.CreateConnectionAsync(ct);
        _channel = await _connection.CreateChannelAsync(
            new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true),
            ct);

        // Idempotent: declaring it again with the same arguments does nothing.
        await _channel.ExchangeDeclareAsync(LedgerEvents.Exchange, ExchangeType.Topic, durable: true, cancellationToken: ct);
        return _channel;
    }

    private async Task CloseConnectionAsync()
    {
        if (_channel is not null)
        {
            await _channel.DisposeAsync();
            _channel = null;
        }

        if (_connection is not null)
        {
            await _connection.DisposeAsync();
            _connection = null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox message {MessageId} not published (attempt {Attempts}), retrying on the next cycle")]
    private static partial void LogPublishFailed(ILogger logger, Exception exception, Guid messageId, int attempts);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox relay cycle failed, retrying on the next cycle")]
    private static partial void LogCycleFailed(ILogger logger, Exception exception);
}
