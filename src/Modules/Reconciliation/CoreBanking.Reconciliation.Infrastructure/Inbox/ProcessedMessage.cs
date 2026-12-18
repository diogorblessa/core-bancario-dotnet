namespace CoreBanking.Reconciliation.Infrastructure.Inbox;

// One row per consumed message, ignored or not. The primary key on MessageId is what makes a second copy a no-op.
public sealed class ProcessedMessage(Guid messageId, DateTimeOffset processedAt)
{
    public Guid MessageId { get; private set; } = messageId;

    public DateTimeOffset ProcessedAt { get; private set; } = processedAt;
}
