using CoreBanking.Reconciliation.Application.Abstractions;

namespace CoreBanking.Reconciliation.Infrastructure.Persistence;

internal sealed class EfUnitOfWork(ReconciliationDbContext db) : IUnitOfWork
{
    public Task SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
