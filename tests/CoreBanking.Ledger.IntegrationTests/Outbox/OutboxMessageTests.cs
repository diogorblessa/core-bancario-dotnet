using CoreBanking.Ledger.Contracts.Events;
using CoreBanking.Ledger.Infrastructure.Outbox;

namespace CoreBanking.Ledger.IntegrationTests.Outbox;

public sealed class OutboxMessageTests
{
    [Fact]
    public void RecordFailure_CountsAttemptsAndKeepsLastError()
    {
        var message = NewMessage();

        message.RecordFailure("first error");
        message.RecordFailure("second error");

        Assert.Equal(2, message.Attempts);
        Assert.Equal("second error", message.LastError);
    }

    [Fact]
    public void RecordFailure_TruncatesLongError()
    {
        var message = NewMessage();

        message.RecordFailure(new string('x', OutboxMessage.MaxLastErrorLength + 500));

        Assert.Equal(OutboxMessage.MaxLastErrorLength, message.LastError!.Length);
    }

    private static OutboxMessage NewMessage() => OutboxMessage.From(
        new JournalEntryPosted(Guid.NewGuid(), new DateOnly(2026, 12, 9), DateTimeOffset.UtcNow, "EXT-1", null, []));
}
