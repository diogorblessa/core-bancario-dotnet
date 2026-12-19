using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

using CoreBanking.Ledger.Contracts.Events;
using CoreBanking.Reconciliation.Domain;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace CoreBanking.Reconciliation.Infrastructure.Messaging;

// Consumes the ledger's events at least once: the ack goes only after the processor commits, so a crash in between
// redelivers the message, and the inbox turns the copy into a no-op.
// A failed message moves on by its kind: a transient failure waits in the retry queue and comes back, while poison,
// a permanent failure or the last attempt goes to the dead-letter queue.
public sealed partial class JournalEntryPostedConsumer(
    IServiceScopeFactory scopes, IConfiguration configuration, ILogger<JournalEntryPostedConsumer> logger)
    : BackgroundService
{
    // At most this many messages delivered and not yet acked: enough to keep the consumer busy without the broker
    // pushing the whole queue into memory.
    public const ushort Prefetch = 10;

    private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(5);

    // Enough to tell the cause in the management UI without copying a whole stack trace into every header.
    private const int LastErrorMaxLength = 500;

    // Strict reading: a constructor parameter missing from the body, or null where the contract does not allow it, is a
    // JsonException. Without this, "{}" deserializes into an event with null lines and the date 0001-01-01.
    private static readonly JsonSerializerOptions EventJson = new(JsonSerializerOptions.Web)
    {
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
    };

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // The API starts even when the broker is down: the consumer tries again every 5 seconds.
        while (true)
        {
            try
            {
                await ConsumeAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                // Also reached when the broker cancels the subscription or closes the channel: connecting again
                // declares the queue and subscribes again.
                LogConnectFailed(logger, ex);
                await Task.Delay(ReconnectDelay, stoppingToken);
            }
        }
    }

    // Connects, subscribes and waits until the host stops or the subscription ends. Deliveries run on the client's
    // dispatcher, one at a time.
    private async Task ConsumeAsync(CancellationToken ct)
    {
        // Read here and not at registration, like the connection strings, so tests can replace it.
        var factory = new ConnectionFactory
        {
            Uri = new Uri(configuration.GetConnectionString("RabbitMq")
                ?? throw new InvalidOperationException("Connection string 'ConnectionStrings:RabbitMq' is missing.")),

            // Off: every lost connection, channel or subscription ends ConsumeAsync, and the loop in ExecuteAsync connects
            // again. The client's recovery covers only a dropped connection, not a subscription the broker cancels (the
            // queue was deleted), and two mechanisms would race on the same channel.
            AutomaticRecoveryEnabled = false,

            // Shown in the management UI's connection list.
            ClientProvidedName = "reconciliation-consumer",
        };

        await using var connection = await factory.CreateConnectionAsync(ct);
        // With confirms, a publish to the retry or dead-letter queue returns only once the broker has the copy.
        await using var channel = await connection.CreateChannelAsync(
            new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true),
            ct);
        await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: Prefetch, global: false, ct);
        await ReconciliationTopology.DeclareAsync(channel, ct);

        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        channel.ChannelShutdownAsync += (_, _) =>
        {
            ended.TrySetResult();
            return Task.CompletedTask;
        };

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += (_, delivery) => HandleAsync(channel, delivery, ct);

        // Raised when the broker cancels the subscription, for example because the queue was deleted.
        consumer.UnregisteredAsync += (_, _) =>
        {
            ended.TrySetResult();
            return Task.CompletedTask;
        };
        await channel.BasicConsumeAsync(ReconciliationTopology.Queue, autoAck: false, consumer, ct);

        await ended.Task.WaitAsync(ct);
        throw new InvalidOperationException("The broker ended the subscription or closed the channel.");
    }

    private async Task HandleAsync(IChannel channel, BasicDeliverEventArgs delivery, CancellationToken ct)
    {
        var retryCount = RetryCount(delivery.BasicProperties);
        try
        {
            if (!TryRead(delivery, out var messageId, out var posted, out var poisonReason))
            {
                // Poison: the content will never be readable, so another attempt would fail the same way.
                LogPoison(logger, delivery.BasicProperties.MessageId, poisonReason);
                await MoveAsync(channel, delivery, ReconciliationTopology.DeadLetterQueue, retryCount, poisonReason, ct);
                return;
            }

            try
            {
                // One scope per message: its own DbContext and transaction.
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<IJournalEntryPostedProcessor>()
                    .ProcessAsync(messageId, posted, ct);
            }
            catch (ReconciliationException ex)
            {
                // Permanent: a business rule rejected the event, and it would reject it again.
                LogPermanentFailure(logger, ex, messageId);
                await MoveAsync(channel, delivery, ReconciliationTopology.DeadLetterQueue, retryCount, ex.Message, ct);
                return;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                // Transient: the database or the network may be back on the next attempt.
                if (retryCount + 1 < ReconciliationTopology.MaxAttempts)
                {
                    LogRetrying(logger, ex, messageId, retryCount + 1);
                    await MoveAsync(channel, delivery, ReconciliationTopology.RetryQueue, retryCount + 1, lastError: null, ct);
                }
                else
                {
                    LogAttemptsExhausted(logger, ex, messageId, ReconciliationTopology.MaxAttempts);
                    await MoveAsync(channel, delivery, ReconciliationTopology.DeadLetterQueue, retryCount, ex.Message, ct);
                }

                return;
            }

            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            // The copy could not be published (or the ack failed): the original goes back to the queue, so nothing is
            // lost. When the host stops mid-message there is no ack at all: the channel closes and the broker
            // redelivers it.
            LogMoveFailed(logger, ex, delivery.BasicProperties.MessageId);
            await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true, ct);
        }
    }

    // Poison checks, in order: an id for the inbox, the event type this consumer knows, and a body that deserializes.
    private static bool TryRead(
        BasicDeliverEventArgs delivery,
        out Guid messageId,
        [NotNullWhen(true)] out JournalEntryPosted? posted,
        out string reason)
    {
        posted = null;
        if (!Guid.TryParse(delivery.BasicProperties.MessageId, out messageId))
        {
            reason = "Message has no valid MessageId.";
            return false;
        }

        if (delivery.BasicProperties.Type != JournalEntryPosted.EventType)
        {
            reason = $"Unexpected message type '{delivery.BasicProperties.Type}'.";
            return false;
        }

        try
        {
            posted = JsonSerializer.Deserialize<JournalEntryPosted>(delivery.Body.Span, EventJson);
        }
        catch (JsonException ex)
        {
            reason = $"Body is not a valid event: {ex.Message}";
            return false;
        }

        if (posted is null)
        {
            reason = "Message body is null.";
            return false;
        }

        if (InvalidContent(posted) is { } invalid)
        {
            reason = invalid;
            posted = null;
            return false;
        }

        reason = string.Empty;
        return true;
    }

    // What the JSON reader cannot check: values that parse but break the contract (see PostedLine).
    private static string? InvalidContent(JournalEntryPosted posted)
    {
        if (posted.JournalEntryId == Guid.Empty)
        {
            return "Event has no JournalEntryId.";
        }

        if (posted.Lines.Count == 0 || posted.Lines.Any(line => line is null))
        {
            return "Event has no lines, or a null line.";
        }

        if (posted.Lines.Any(line => line.Side is not ("Debit" or "Credit") || line.Amount <= 0m))
        {
            return "Event has a line with an unknown side or a non-positive amount.";
        }

        return null;
    }

    // Our own header, set when the message is republished. Missing, or of a type we never write, means none yet.
    private static int RetryCount(IReadOnlyBasicProperties properties) =>
        properties.Headers?.TryGetValue(ReconciliationTopology.RetryCountHeader, out var value) == true
            ? value switch
            {
                int count => count,
                long count => (int)count,
                _ => 0,
            }
            : 0;

    // Publishes a copy to the queue, through the default exchange, with the same body, MessageId and Type, and only
    // after the broker confirms the copy acks the original. A crash in between leaves two copies, and the inbox
    // absorbs the second one because the MessageId is the same.
    private static async Task MoveAsync(
        IChannel channel, BasicDeliverEventArgs delivery, string queue, int retryCount, string? lastError,
        CancellationToken ct)
    {
        var properties = new BasicProperties(delivery.BasicProperties)
        {
            Headers = new Dictionary<string, object?>(delivery.BasicProperties.Headers ?? new Dictionary<string, object?>())
            {
                [ReconciliationTopology.RetryCountHeader] = retryCount,
            },
        };
        if (lastError is not null)
        {
            properties.Headers[ReconciliationTopology.LastErrorHeader] =
                lastError.Length <= LastErrorMaxLength ? lastError : lastError[..LastErrorMaxLength];
        }

        await channel.BasicPublishAsync(exchange: "", routingKey: queue, mandatory: true, properties, delivery.Body, ct);
        await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, ct);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reconciliation consumer could not connect or lost its subscription, retrying in 5 seconds")]
    private static partial void LogConnectFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Message {MessageId} failed, retry {Retry} in 5 seconds")]
    private static partial void LogRetrying(ILogger logger, Exception exception, Guid messageId, int retry);

    [LoggerMessage(Level = LogLevel.Error, Message = "Message {MessageId} failed {Attempts} times and goes to the dead-letter queue")]
    private static partial void LogAttemptsExhausted(ILogger logger, Exception exception, Guid messageId, int attempts);

    [LoggerMessage(Level = LogLevel.Error, Message = "Message {MessageId} was rejected by a business rule and goes to the dead-letter queue")]
    private static partial void LogPermanentFailure(ILogger logger, Exception exception, Guid messageId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Message {MessageId} is unreadable and goes to the dead-letter queue: {Reason}")]
    private static partial void LogPoison(ILogger logger, string? messageId, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Message {MessageId} could not be moved and goes back to the queue")]
    private static partial void LogMoveFailed(ILogger logger, Exception exception, string? messageId);
}
