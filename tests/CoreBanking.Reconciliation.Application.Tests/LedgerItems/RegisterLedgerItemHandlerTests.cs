using CoreBanking.Ledger.Contracts.Events;
using CoreBanking.Reconciliation.Application.LedgerItems;
using CoreBanking.Reconciliation.Application.Tests.Fakes;
using CoreBanking.Reconciliation.Domain;

namespace CoreBanking.Reconciliation.Application.Tests.LedgerItems;

public class RegisterLedgerItemHandlerTests
{
    private static readonly DateOnly BookingDate = new(2026, 12, 18);
    private static readonly DateTimeOffset RecordedAt = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    private readonly InMemoryLedgerItemRepository _items = new();
    private readonly RegisterLedgerItemHandler _handler;

    public RegisterLedgerItemHandlerTests() => _handler = new RegisterLedgerItemHandler(_items);

    [Fact]
    public void DepositEvent_CreatesPositiveItem()
    {
        var posted = Event(
            "DEP-1",
            new PostedLine(Guid.NewGuid(), LedgerEvents.SettlementAccountCode, "Debit", 100m),
            new PostedLine(Guid.NewGuid(), "4.1.1.000001", "Credit", 100m));

        var item = _handler.Handle(posted);

        Assert.NotNull(item);
        Assert.Equal(100m, item.Amount);
        Assert.Equal(posted.JournalEntryId, item.JournalEntryId);
        Assert.Equal("DEP-1", item.ExternalReference);
        Assert.Equal(BookingDate, item.BookingDate);
        Assert.Equal(RecordedAt, item.RecordedAt);
        Assert.Same(item, Assert.Single(_items.Items));
    }

    [Fact]
    public void WithdrawalEvent_CreatesNegativeItem()
    {
        var posted = Event(
            "SAQ-1",
            new PostedLine(Guid.NewGuid(), "4.1.1.000001", "Debit", 40m),
            new PostedLine(Guid.NewGuid(), LedgerEvents.SettlementAccountCode, "Credit", 40m));

        var item = _handler.Handle(posted);

        Assert.NotNull(item);
        Assert.Equal(-40m, item.Amount);
        Assert.Single(_items.Items);
    }

    [Fact]
    public void TransferEvent_IsIgnored()
    {
        var posted = Event(
            "TRF-1",
            new PostedLine(Guid.NewGuid(), "4.1.1.000001", "Debit", 25m),
            new PostedLine(Guid.NewGuid(), "4.1.1.000002", "Credit", 25m));

        var item = _handler.Handle(posted);

        Assert.Null(item);
        Assert.Empty(_items.Items);
    }

    [Fact]
    public void SettlementLineWithoutReference_Throws()
    {
        var posted = Event(
            null,
            new PostedLine(Guid.NewGuid(), LedgerEvents.SettlementAccountCode, "Debit", 100m),
            new PostedLine(Guid.NewGuid(), "4.1.1.000001", "Credit", 100m));

        var ex = Assert.Throws<ReconciliationException>(() => _handler.Handle(posted));

        Assert.Equal("ledger_item.external_reference_required", ex.Code);
        Assert.Empty(_items.Items);
    }

    private static JournalEntryPosted Event(string? reference, params PostedLine[] lines) =>
        new(Guid.NewGuid(), BookingDate, RecordedAt, reference, ReversalOf: null, lines);
}
