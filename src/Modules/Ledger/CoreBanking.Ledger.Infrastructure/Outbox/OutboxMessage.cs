using System.Text.Json;

using CoreBanking.Ledger.Contracts.Events;

namespace CoreBanking.Ledger.Infrastructure.Outbox;

// An event saved in the same transaction as the change that caused it. A publisher sends it later and sets ProcessedAt.
public sealed class OutboxMessage
{
    public Guid Id { get; private set; }

    public string Type { get; private set; } = string.Empty;

    public string Payload { get; private set; } = string.Empty;

    public DateTimeOffset OccurredAt { get; private set; }

    public DateTimeOffset? ProcessedAt { get; private set; }

    // Used by EF Core to materialize messages from the database.
    private OutboxMessage()
    {
    }

    public static OutboxMessage From(JournalEntryPosted posted) => new()
    {
        Id = Guid.NewGuid(),
        Type = nameof(JournalEntryPosted),
        Payload = JsonSerializer.Serialize(posted, JsonSerializerOptions.Web),
        OccurredAt = posted.RecordedAt,
    };
}
