using System.Text.Json;

using CoreBanking.Ledger.Contracts.Events;

namespace CoreBanking.Ledger.Infrastructure.Outbox;

// An event saved in the same transaction as the change that caused it. A publisher sends it later and sets ProcessedAt.
public sealed class OutboxMessage
{
    public const int MaxLastErrorLength = 2000;

    // The exact size of a W3C traceparent: 00-<32 hex>-<16 hex>-<2 hex>.
    public const int TraceParentLength = 55;

    public Guid Id { get; private set; }

    public string Type { get; private set; } = string.Empty;

    public string Payload { get; private set; } = string.Empty;

    public DateTimeOffset OccurredAt { get; private set; }

    public DateTimeOffset? ProcessedAt { get; private set; }

    // Assigned by the database (IDENTITY). The publisher reads pending messages in this order.
    public long Sequence { get; private set; }

    public int Attempts { get; private set; }

    public string? LastError { get; private set; }

    // The trace of the request that caused the event, so the relay can continue it. Null: there was none.
    public string? TraceParent { get; private set; }

    // Used by EF Core to materialize messages from the database.
    private OutboxMessage()
    {
    }

    public static OutboxMessage From(JournalEntryPosted posted, string? traceParent = null) => new()
    {
        Id = Guid.NewGuid(),
        Type = JournalEntryPosted.EventType,
        Payload = JsonSerializer.Serialize(posted, JsonSerializerOptions.Web),
        OccurredAt = posted.RecordedAt,
        TraceParent = traceParent,
    };

    // Called only after the broker confirms the message.
    public void MarkProcessed(DateTimeOffset at) => ProcessedAt = at;

    // The message stays pending and is retried on the next cycle; only the last error is kept.
    public void RecordFailure(string error)
    {
        Attempts++;
        LastError = error.Length > MaxLastErrorLength ? error[..MaxLastErrorLength] : error;
    }
}
