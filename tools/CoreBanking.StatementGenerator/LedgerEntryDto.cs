namespace CoreBanking.StatementGenerator;

// One line of GET /accounts/by-code/{code}/entries. The tool talks to the API over HTTP only,
// so it keeps its own copy of the shape instead of referencing the ledger projects.
public sealed record LedgerEntryDto(
    Guid JournalEntryId,
    string? ExternalReference,
    DateOnly BookingDate,
    string Side,
    decimal Amount);
