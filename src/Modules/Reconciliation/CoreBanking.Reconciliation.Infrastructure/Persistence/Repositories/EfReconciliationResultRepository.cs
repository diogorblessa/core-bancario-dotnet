using CoreBanking.Reconciliation.Application.Abstractions;
using CoreBanking.Reconciliation.Domain.Matching;
using CoreBanking.Reconciliation.Infrastructure.Persistence.Configurations;

using Microsoft.EntityFrameworkCore;

namespace CoreBanking.Reconciliation.Infrastructure.Persistence.Repositories;

internal sealed class EfReconciliationResultRepository(ReconciliationDbContext db) : IReconciliationResultRepository
{
    public async Task ReplaceAsync(DateOnly date, IReadOnlyList<ReconciliationResult> results, CancellationToken ct)
    {
        // The DELETE runs now, not in SaveChanges. Without a transaction, a failed save would lose the old results.
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Replacing reconciliation results requires an open transaction.");
        }

        await db.ReconciliationResults.Where(r => r.Date == date).ExecuteDeleteAsync(ct);

        // The position is part of the key, so it is set before the entry starts being tracked. Add would track every
        // result with position 0, and the second one would clash with the first.
        for (var i = 0; i < results.Count; i++)
        {
            var entry = db.Entry(results[i]);
            entry.Property(ReconciliationResultConfiguration.Position).CurrentValue = i;
            entry.State = EntityState.Added;
        }
    }

    // Read-only: the results are shown, never changed in place.
    public async Task<IReadOnlyList<ReconciliationResult>> GetAsync(DateOnly date, CancellationToken ct) =>
        await db.ReconciliationResults
            .AsNoTracking()
            .Where(r => r.Date == date)
            .OrderBy(r => EF.Property<int>(r, ReconciliationResultConfiguration.Position))
            .ToListAsync(ct);
}
