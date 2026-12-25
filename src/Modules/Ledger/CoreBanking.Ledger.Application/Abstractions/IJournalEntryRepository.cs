using CoreBanking.Ledger.Domain.Entries;

namespace CoreBanking.Ledger.Application.Abstractions;

public interface IJournalEntryRepository
{
    void Add(JournalEntry entry);

    Task<JournalEntry?> GetByIdAsync(Guid id, CancellationToken ct);

    Task<bool> HasReversalAsync(Guid entryId, CancellationToken ct);

    // Oldest first, up to the end of asOf; null means every entry.
    Task<(int TotalItems, IReadOnlyList<AccountStatementLine> Items)> GetStatementAsync(
        Guid accountId,
        DateOnly? asOf,
        int page,
        int pageSize,
        CancellationToken ct);

    Task<IReadOnlyList<AccountDayEntry>> GetDayEntriesAsync(
        Guid accountId,
        DateOnly date,
        int page,
        int pageSize,
        CancellationToken ct);
}
