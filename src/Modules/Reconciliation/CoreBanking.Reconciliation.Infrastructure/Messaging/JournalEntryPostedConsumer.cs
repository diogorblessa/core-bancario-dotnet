using System.Text.Json;

using CoreBanking.Ledger.Contracts.Events;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace CoreBanking.Reconciliation.Infrastructure.Messaging;

// Consumes the ledger's events at least once: the ack goes only after the processor commits, so a crash in between
// redelivers the message, and the inbox turns the copy into a no-op.
public sealed partial class JournalEntryPostedConsumer(
    IServiceScopeFactory scopes, IConfiguration configuration, ILogger<JournalEntryPostedConsumer> logger)
    : BackgroundService
{
    // At most this many messages delivered and not yet acked: enough to keep the consumer busy without the broker
    // pushing the whole queue into memory.
    public const ushort Prefetch = 10;

    private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(5);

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
                LogConnectFailed(logger, ex);
                await Task.Delay(ReconnectDelay, stoppingToken);
            }
        }
    }

    // Connects, subscribes and waits until the host stops. Deliveries run on the client's dispatcher, one at a time.
    private async Task ConsumeAsync(CancellationToken ct)
    {
        // Read here and not at registration, like the connection strings, so tests can replace it.
        var factory = new ConnectionFactory
        {
            Uri = new Uri(configuration.GetConnectionString("RabbitMq")
                ?? throw new InvalidOperationException("Connection string 'ConnectionStrings:RabbitMq' is missing.")),

            // Reconnects a dropped connection and subscribes the consumer again. The first connection is the loop's job.
            AutomaticRecoveryEnabled = true,

            // Shown in the management UI's connection list.
            ClientProvidedName = "reconciliation-consumer",
        };

        await using var connection = await factory.CreateConnectionAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: Prefetch, global: false, ct);
        await ReconciliationTopology.DeclareAsync(channel, ct);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += (_, delivery) => HandleAsync(channel, delivery, ct);
        await channel.BasicConsumeAsync(ReconciliationTopology.Queue, autoAck: false, consumer, ct);

        await Task.Delay(Timeout.Infinite, ct);
    }

    private async Task HandleAsync(IChannel channel, BasicDeliverEventArgs delivery, CancellationToken ct)
    {
        try
        {
            var messageId = Guid.Parse(delivery.BasicProperties.MessageId
                ?? throw new InvalidOperationException("Message has no MessageId."));
            var posted = JsonSerializer.Deserialize<JournalEntryPosted>(delivery.Body.Span, JsonSerializerOptions.Web)
                ?? throw new InvalidOperationException("Message body is null.");

            // One scope per message: its own DbContext and transaction.
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IJournalEntryPostedProcessor>().ProcessAsync(messageId, posted, ct);

            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            // For now every failure goes back to the queue. Retry with a delay and the dead-letter queue come next.
            // When the host stops mid-message there is no ack at all: the channel closes and the broker redelivers it.
            LogProcessingFailed(logger, ex, delivery.BasicProperties.MessageId);
            await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true, ct);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reconciliation consumer could not connect, retrying in 5 seconds")]
    private static partial void LogConnectFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Message {MessageId} failed and goes back to the queue")]
    private static partial void LogProcessingFailed(ILogger logger, Exception exception, string? messageId);
}
