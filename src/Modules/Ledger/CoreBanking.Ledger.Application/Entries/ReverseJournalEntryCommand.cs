namespace CoreBanking.Ledger.Application.Entries;

public sealed record ReverseJournalEntryCommand(Guid JournalEntryId, DateOnly? BookingDate);
