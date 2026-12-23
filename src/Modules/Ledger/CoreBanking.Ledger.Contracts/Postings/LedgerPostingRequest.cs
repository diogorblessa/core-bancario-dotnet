namespace CoreBanking.Ledger.Contracts.Postings;

public sealed record LedgerPostingRequest(
    DateOnly BookingDate, string Description, string ExternalReference, IReadOnlyList<LedgerPostingLine> Lines);
