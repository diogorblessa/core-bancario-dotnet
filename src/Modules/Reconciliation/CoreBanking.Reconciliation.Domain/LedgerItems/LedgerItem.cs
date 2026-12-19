namespace CoreBanking.Reconciliation.Domain.LedgerItems;

public sealed class LedgerItem
{
    public const int MaxExternalReferenceLength = 100;

    public Guid JournalEntryId { get; private set; }

    public string ExternalReference { get; private set; } = string.Empty;

    public DateOnly BookingDate { get; private set; }

    public DateTimeOffset RecordedAt { get; private set; }

    public decimal Amount { get; private set; }

    // Used by EF Core to materialize ledger items from the database.
    private LedgerItem()
    {
    }

    public static LedgerItem Create(
        Guid journalEntryId,
        string? externalReference,
        DateOnly bookingDate,
        DateTimeOffset recordedAt,
        decimal amount)
    {
        if (string.IsNullOrWhiteSpace(externalReference))
        {
            throw new ReconciliationException(
                "ledger_item.external_reference_required",
                "Ledger item external reference is required.");
        }

        // The statement parser trims every field. The ledger keeps the reference as it was sent, so the item trims it
        // too, or "PIX-1 " would never match the line "PIX-1".
        externalReference = externalReference.Trim();

        if (externalReference.Length > MaxExternalReferenceLength)
        {
            throw new ReconciliationException(
                "ledger_item.external_reference_too_long",
                $"Ledger item external reference must have at most {MaxExternalReferenceLength} characters.");
        }

        if (amount == 0m || decimal.Round(amount, 2) != amount)
        {
            throw new ReconciliationException(
                "ledger_item.invalid_amount",
                "Ledger item amount must be non-zero and have at most 2 decimal places.");
        }

        return new LedgerItem
        {
            JournalEntryId = journalEntryId,
            ExternalReference = externalReference,
            BookingDate = bookingDate,
            RecordedAt = recordedAt,
            Amount = amount,
        };
    }
}
