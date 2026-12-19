using CoreBanking.Reconciliation.Domain.LedgerItems;

namespace CoreBanking.Reconciliation.Domain.Tests.LedgerItems;

public class LedgerItemTests
{
    private static readonly DateOnly BookingDate = new(2026, 12, 14);
    private static readonly DateTimeOffset RecordedAt = new(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_WithoutReference_Throws()
    {
        var ex = Assert.Throws<ReconciliationException>(
            () => LedgerItem.Create(Guid.NewGuid(), null, BookingDate, RecordedAt, 100m));

        Assert.Equal("ledger_item.external_reference_required", ex.Code);
    }

    [Fact]
    public void Create_WithTooLongReference_Throws()
    {
        var reference = new string('R', LedgerItem.MaxExternalReferenceLength + 1);

        var ex = Assert.Throws<ReconciliationException>(
            () => LedgerItem.Create(Guid.NewGuid(), reference, BookingDate, RecordedAt, 100m));

        Assert.Equal("ledger_item.external_reference_too_long", ex.Code);
    }

    [Fact]
    public void Create_WithZeroAmount_Throws()
    {
        var ex = Assert.Throws<ReconciliationException>(
            () => LedgerItem.Create(Guid.NewGuid(), "DEP-1", BookingDate, RecordedAt, 0m));

        Assert.Equal("ledger_item.invalid_amount", ex.Code);
    }

    [Fact]
    public void Create_WithThreeDecimals_Throws()
    {
        var ex = Assert.Throws<ReconciliationException>(
            () => LedgerItem.Create(Guid.NewGuid(), "DEP-1", BookingDate, RecordedAt, 10.005m));

        Assert.Equal("ledger_item.invalid_amount", ex.Code);
    }

    [Fact]
    public void Create_WithNegativeAmount_IsValid()
    {
        var journalEntryId = Guid.NewGuid();

        var item = LedgerItem.Create(journalEntryId, "SAQ-1", BookingDate, RecordedAt, -50.25m);

        Assert.Equal(journalEntryId, item.JournalEntryId);
        Assert.Equal("SAQ-1", item.ExternalReference);
        Assert.Equal(BookingDate, item.BookingDate);
        Assert.Equal(RecordedAt, item.RecordedAt);
        Assert.Equal(-50.25m, item.Amount);
    }

    // The statement parser trims every field, so an untrimmed ledger reference would never match its line.
    [Fact]
    public void Create_WithSpacesAroundReference_TrimsIt()
    {
        var item = LedgerItem.Create(Guid.NewGuid(), "  PIX-1 ", BookingDate, RecordedAt, 10m);

        Assert.Equal("PIX-1", item.ExternalReference);
    }
}
