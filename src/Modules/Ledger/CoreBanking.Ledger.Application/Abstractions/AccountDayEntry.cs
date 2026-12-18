using CoreBanking.Ledger.Domain.Accounts;

namespace CoreBanking.Ledger.Application.Abstractions;

public sealed record AccountDayEntry(
    Guid JournalEntryId,
    string? ExternalReference,
    DateOnly BookingDate,
    PostingSide Side,
    decimal Amount);
