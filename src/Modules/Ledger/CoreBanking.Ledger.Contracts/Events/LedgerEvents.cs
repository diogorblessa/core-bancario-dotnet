namespace CoreBanking.Ledger.Contracts.Events;

// Where the ledger publishes its events in RabbitMQ. Consumers bind their queues to this exchange and routing key.
public static class LedgerEvents
{
    // Topic exchange, durable. Declared by the ledger's outbox relay.
    public const string Exchange = "ledger.events";

    public const string JournalEntryPostedRoutingKey = "journal-entry.posted";

    // The account whose lines mirror the external bank statement. Deposits debit it; withdrawals credit it.
    public const string SettlementAccountCode = "1.1.2";
}
