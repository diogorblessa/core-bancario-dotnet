using CoreBanking.Credit.Application.Abstractions;

namespace CoreBanking.Credit.Infrastructure.Persistence;

internal sealed class EfUnitOfWork(CreditDbContext db) : IUnitOfWork
{
    public Task SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
