using CoreBanking.Ledger.Contracts.Events;

using RabbitMQ.Client;

namespace CoreBanking.Reconciliation.Infrastructure.Messaging;

// The queues this module reads from, bound to the ledger's exchange.
public static class ReconciliationTopology
{
    public const string Queue = "reconciliation.journal-entries";

    // Idempotent: declaring what already exists with the same arguments does nothing, so the relay and the consumer
    // can start in any order. Durable, so the queue and its persistent messages survive a broker restart.
    public static async Task DeclareAsync(IChannel channel, CancellationToken ct)
    {
        await channel.ExchangeDeclareAsync(LedgerEvents.Exchange, ExchangeType.Topic, durable: true, cancellationToken: ct);
        await channel.QueueDeclareAsync(Queue, durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
        await channel.QueueBindAsync(Queue, LedgerEvents.Exchange, LedgerEvents.JournalEntryPostedRoutingKey, cancellationToken: ct);
    }
}
