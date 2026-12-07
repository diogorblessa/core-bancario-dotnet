using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Domain.Periods;

using Microsoft.EntityFrameworkCore;

namespace CoreBanking.Ledger.Infrastructure.Persistence.Repositories;

// The single calendar row comes from the migration seed. The lock hints only last beyond the read inside a
// transaction, which the API opens for every write (HandlerRunner).
internal sealed class EfAccountingCalendarRepository(LedgerDbContext db) : IAccountingCalendarRepository
{
    // HOLDLOCK keeps the shared lock until commit. Postings do not block each other (shared locks are compatible),
    // but a close cannot write the calendar while a posting that read it as open is still running.
    public Task<AccountingCalendar> GetAsync(CancellationToken ct) =>
        db.AccountingCalendars
            .FromSql($"SELECT * FROM [ledger].[AccountingCalendar] WITH (HOLDLOCK)")
            .SingleAsync(ct);

    // UPDLOCK lets only one close read the calendar at a time. With two shared locks, each close would wait
    // for the other to release its lock before writing: a deadlock.
    public Task<AccountingCalendar> GetForUpdateAsync(CancellationToken ct) =>
        db.AccountingCalendars
            .FromSql($"SELECT * FROM [ledger].[AccountingCalendar] WITH (UPDLOCK, HOLDLOCK)")
            .SingleAsync(ct);
}
