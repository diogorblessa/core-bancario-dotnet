namespace CoreBanking.Ledger.Contracts.Postings;

// Replayed: the key had already been used by this same request, and nothing new was posted.
public sealed record LedgerPostingResult(Guid JournalEntryId, bool Replayed);
