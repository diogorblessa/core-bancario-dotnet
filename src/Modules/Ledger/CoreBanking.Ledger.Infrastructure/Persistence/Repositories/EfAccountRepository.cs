using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Domain;
using CoreBanking.Ledger.Domain.Accounts;

using Microsoft.EntityFrameworkCore;

namespace CoreBanking.Ledger.Infrastructure.Persistence.Repositories;

internal sealed class EfAccountRepository(LedgerDbContext db) : IAccountRepository
{
    public Task<Account?> GetByIdAsync(Guid id, CancellationToken ct) =>
        db.Accounts.SingleOrDefaultAsync(a => a.Id == id, ct);

    // The settlement account comes from the migration seed, so a missing code is a broken database.
    public Task<Account> GetByCodeAsync(string code, CancellationToken ct) =>
        db.Accounts.SingleAsync(a => a.Code == code, ct);

    public Task<Account?> FindByCodeAsync(string code, CancellationToken ct) =>
        db.Accounts.SingleOrDefaultAsync(a => a.Code == code, ct);

    public async Task<IReadOnlyList<Account>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        await db.Accounts.Where(a => ids.Contains(a.Id)).ToListAsync(ct);

    public void Add(Account account) => db.Accounts.Add(account);

    // Summed by the database: the postings are never loaded into memory.
    public async Task<PostingTotals> GetPostingTotalsAsync(Guid accountId, DateOnly asOf, CancellationToken ct)
    {
        var totals = await db.Database.SqlQuery<SideTotal>($"""
            SELECT p.Side, SUM(p.Amount) AS Total
            FROM ledger.Postings AS p
            INNER JOIN ledger.JournalEntries AS e ON e.Id = p.JournalEntryId
            WHERE p.AccountId = {accountId} AND e.BookingDate <= {asOf}
            GROUP BY p.Side
            """).ToListAsync(ct);

        Money TotalOf(PostingSide side) =>
            Money.Of(totals.SingleOrDefault(t => t.Side == side.ToString())?.Total ?? 0m);

        return new PostingTotals(TotalOf(PostingSide.Debit), TotalOf(PostingSide.Credit));
    }

    private sealed record SideTotal(string Side, decimal Total);
}
