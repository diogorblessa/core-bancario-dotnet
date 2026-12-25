using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Domain.Entries;

using Microsoft.EntityFrameworkCore;

namespace CoreBanking.Ledger.Infrastructure.Persistence.Repositories;

internal sealed class EfJournalEntryRepository(LedgerDbContext db) : IJournalEntryRepository
{
    public void Add(JournalEntry entry) => db.JournalEntries.Add(entry);

    public Task<JournalEntry?> GetByIdAsync(Guid id, CancellationToken ct) =>
        db.JournalEntries.Include(e => e.Postings).SingleOrDefaultAsync(e => e.Id == id, ct);

    public Task<bool> HasReversalAsync(Guid entryId, CancellationToken ct) =>
        db.JournalEntries.AnyAsync(e => e.ReversalOf == entryId, ct);

    // Oldest first, like a bank statement. The posting id only breaks ties, so pages never overlap.
    public async Task<(int TotalItems, IReadOnlyList<AccountStatementLine> Items)> GetStatementAsync(
        Guid accountId,
        DateOnly? asOf,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var lines =
            from e in db.JournalEntries
            from p in e.Postings
            where p.AccountId == accountId && (asOf == null || e.BookingDate <= asOf)
            select new { e.Id, e.BookingDate, e.RecordedAt, e.Description, PostingId = p.Id, p.Side, p.Amount };

        var totalItems = await lines.CountAsync(ct);
        var rows = await lines
            .OrderBy(l => l.BookingDate)
            .ThenBy(l => l.RecordedAt)
            .ThenBy(l => l.PostingId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var items = rows
            .Select(r => new AccountStatementLine(r.Id, r.BookingDate, r.Description, r.Side, r.Amount.Amount))
            .ToList();

        return (totalItems, items);
    }

    // In recording order. The posting id only breaks ties, so pages never overlap.
    public async Task<IReadOnlyList<AccountDayEntry>> GetDayEntriesAsync(
        Guid accountId,
        DateOnly date,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var rows = await (
            from e in db.JournalEntries
            from p in e.Postings
            where p.AccountId == accountId && e.BookingDate == date
            orderby e.RecordedAt, p.Id
            select new { e.Id, e.ExternalReference, e.BookingDate, p.Side, p.Amount })
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return rows
            .Select(r => new AccountDayEntry(r.Id, r.ExternalReference, r.BookingDate, r.Side, r.Amount.Amount))
            .ToList();
    }
}
