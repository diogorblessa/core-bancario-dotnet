using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Domain.Periods;

using Microsoft.EntityFrameworkCore;

namespace CoreBanking.Ledger.Infrastructure.Persistence.Repositories;

internal sealed class EfAccountingCalendarRepository(LedgerDbContext db) : IAccountingCalendarRepository
{
    // The single calendar row comes from the migration seed.
    public Task<AccountingCalendar> GetAsync(CancellationToken ct) => db.AccountingCalendars.SingleAsync(ct);
}
