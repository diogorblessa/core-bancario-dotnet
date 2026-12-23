using CoreBanking.Credit.Application.Abstractions;

using Microsoft.EntityFrameworkCore;

namespace CoreBanking.Credit.Infrastructure.Persistence;

internal sealed class EfUnitOfWork(CreditDbContext db) : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyConflictException(ex);
        }
    }
}
