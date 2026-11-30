namespace CoreBanking.Ledger.Contracts.Events;

// Published for every journal entry the ledger saves, including reversals. Other modules read only this contract.
public sealed record JournalEntryPosted(
    Guid JournalEntryId,
    DateOnly BookingDate,
    DateTimeOffset RecordedAt,
    string? ExternalReference,
    Guid? ReversalOf,
    IReadOnlyList<PostedLine> Lines);

// Side is "Debit" or "Credit". Amount is always positive, in BRL.
public sealed record PostedLine(Guid AccountId, string AccountCode, string Side, decimal Amount);
