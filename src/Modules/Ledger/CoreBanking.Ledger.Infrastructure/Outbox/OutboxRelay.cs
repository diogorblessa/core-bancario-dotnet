using System.Diagnostics;
using System.Diagnostics.Metrics;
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
    IServiceScopeFactory scopes, IConfiguration configuration, TimeProvider time, IMeterFactory meters, ILogger<OutboxRelay> logger)
    : BackgroundService, IAsyncDisposable
{
    public const int BatchSize = 100;

    // The name the hosts listen to (CoreBanking.*).
    public const string TelemetryName = "CoreBanking.Ledger.Outbox";

    private static readonly ActivitySource Telemetry = new(TelemetryName);

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    private readonly PendingAge _oldestPending = new(meters, time);

    // Created on first use and kept between cycles. Dropped after any failure; the next cycle connects again.
    private IConnection? _connection;

    private IChannel? _channel;

    // One cycle: publishes up to BatchSize pending messages in Sequence order and returns how many the broker confirmed.
    public async Task<int> PublishPendingAsync(CancellationToken ct)
    {
        _oldestPending.Asking();
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LedgerDbContext>();
        var pending = await db.OutboxMessages
            .Where(m => m.ProcessedAt == null)
            .OrderBy(m => m.Sequence)
            .Take(BatchSize)
            .ToListAsync(ct);
        _oldestPending.Since(pending.FirstOrDefault()?.OccurredAt);

        if (pending.Count == 0)
        {
            return 0;
        }

        var published = 0;
        IChannel? channel = null;
        foreach (var message in pending)
        {
            // Ends after the catch, so a failure is logged in the trace of the request, even when it is the connection.
            using var activity = StartPublish(message);
            try
            {
                channel ??= await GetChannelAsync(ct);
                await PublishAsync(channel, message, ct);
                message.MarkProcessed(time.GetUtcNow());
                published++;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                // Stops at the first failure, so no later message overtakes it. The confirmed ones are still saved below.
                activity?.SetStatus(ActivityStatusCode.Error);
                message.RecordFailure(ex.Message);
                LogPublishFailed(logger, ex, message.Id, message.Attempts);
                await CloseConnectionAsync();
                break;
            }
        }

        await db.SaveChangesAsync(ct);
        _oldestPending.Since(
            published < pending.Count ? pending[published].OccurredAt
            : pending.Count == BatchSize ? pending[^1].OccurredAt // There may be more behind a full batch.
            : null);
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

    // Continues the trace of the request, which ended long ago. Without a readable one, starts a new trace.
    private static Activity? StartPublish(OutboxMessage message)
    {
        ActivityContext.TryParse(message.TraceParent, null, isRemote: true, out var request);
        return Telemetry.StartActivity("outbox publish", ActivityKind.Internal, request);
    }

    // Returns after the broker's confirm. Throws on a nack and, with mandatory, when no queue is bound.
    private static async Task PublishAsync(IChannel channel, OutboxMessage message, CancellationToken ct)
    {
        var properties = new BasicProperties
        {
            MessageId = message.Id.ToString(),
            Type = message.Type,
            ContentType = "application/json",
            DeliveryMode = DeliveryModes.Persistent,
        };

        await channel.BasicPublishAsync(
            LedgerEvents.Exchange,
            LedgerEvents.JournalEntryPostedRoutingKey,
            mandatory: true,
            properties,
            Encoding.UTF8.GetBytes(message.Payload),
            ct);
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

    // How long the oldest pending message has waited. Worked out when it is read, so it grows even if the loop is stuck.
    private sealed class PendingAge
    {
        // UTC ticks, 0 when nothing is pending. Written by the relay and read by the metrics thread.
        private long _since;

        private readonly TimeProvider _time;

        public PendingAge(IMeterFactory meters, TimeProvider time)
        {
            _time = time;
            meters.Create(TelemetryName).CreateObservableGauge(
                "corebanking.outbox.oldest_pending.age",
                () => Interlocked.Read(ref _since) is var since and not 0
                    ? TimeSpan.FromTicks(_time.GetUtcNow().UtcTicks - since).TotalSeconds
                    : 0,
                unit: "s",
                description: "Age of the oldest outbox message not published yet");
        }

        // Until the database answers, an empty outbox is only a guess: with no answer the age grows, instead of staying 0.
        public void Asking() => Interlocked.CompareExchange(ref _since, _time.GetUtcNow().UtcTicks, 0);

        public void Since(DateTimeOffset? occurredAt) => Interlocked.Exchange(ref _since, occurredAt?.UtcTicks ?? 0);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox message {MessageId} not published (attempt {Attempts}), retrying on the next cycle")]
    private static partial void LogPublishFailed(ILogger logger, Exception exception, Guid messageId, int attempts);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox relay cycle failed, retrying on the next cycle")]
    private static partial void LogCycleFailed(ILogger logger, Exception exception);
}
