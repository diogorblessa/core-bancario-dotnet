using CoreBanking.Ledger.Contracts.Events;

namespace CoreBanking.Reconciliation.Infrastructure.Messaging;

// What the consumer does with each event. Returns normally for a message that was already processed.
public interface IJournalEntryPostedProcessor
{
    Task ProcessAsync(Guid messageId, JournalEntryPosted posted, CancellationToken ct);
}
