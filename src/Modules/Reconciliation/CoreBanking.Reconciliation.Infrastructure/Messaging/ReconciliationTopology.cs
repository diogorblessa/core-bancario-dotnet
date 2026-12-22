using CoreBanking.Ledger.Contracts.Events;

using RabbitMQ.Client;

namespace CoreBanking.Reconciliation.Infrastructure.Messaging;

// The queues this module reads from, bound to the ledger's exchange, and the ones a failed message moves to.
public static class ReconciliationTopology
{
    public const string Queue = "reconciliation.journal-entries";

    // Holds a failed message for RetryDelay, then the broker sends it back to Queue. Nobody consumes it.
    public const string RetryQueue = "reconciliation.journal-entries.retry";

    // Messages that will not succeed: poison, permanent failures and transient ones out of attempts. Read by people.
    public const string DeadLetterQueue = "reconciliation.journal-entries.dlq";

    // The first delivery and two retries, like the ledger's IdempotentExecutor.
    public const int MaxAttempts = 3;

    public static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);

    // Retries already made. Missing on the first delivery.
    public const string RetryCountHeader = "x-retry-count";

    // Why the message went to the dead-letter queue.
    public const string LastErrorHeader = "x-last-error";

    // Idempotent: declaring what already exists with the same arguments does nothing, so the relay and the consumer
    // can start in any order. Durable, so the queue and its persistent messages survive a broker restart.
    public static async Task DeclareAsync(IChannel channel, CancellationToken ct)
    {
        await channel.ExchangeDeclareAsync(LedgerEvents.Exchange, ExchangeType.Topic, durable: true, cancellationToken: ct);
        await channel.QueueDeclareAsync(Queue, durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
        await channel.QueueBindAsync(Queue, LedgerEvents.Exchange, LedgerEvents.JournalEntryPostedRoutingKey, cancellationToken: ct);

        // When a message's TTL runs out, the broker dead-letters it through the default exchange (""), which routes
        // by queue name: back to Queue. A queue's arguments never change: redeclaring it with others fails with
        // PRECONDITION_FAILED.
        await channel.QueueDeclareAsync(RetryQueue, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-message-ttl"] = (int)RetryDelay.TotalMilliseconds,
                ["x-dead-letter-exchange"] = "",
                ["x-dead-letter-routing-key"] = Queue,
            },
            cancellationToken: ct);

        await channel.QueueDeclareAsync(DeadLetterQueue, durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
    }
}
