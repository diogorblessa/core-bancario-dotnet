using CoreBanking.Reconciliation.Application.Abstractions;
using CoreBanking.Reconciliation.Domain.Matching;
using CoreBanking.Reconciliation.Infrastructure.Persistence.Configurations;

using Microsoft.EntityFrameworkCore;

namespace CoreBanking.Reconciliation.Infrastructure.Persistence.Repositories;

internal sealed class EfReconciliationResultRepository(ReconciliationDbContext db) : IReconciliationResultRepository
{
    public async Task ReplaceAsync(DateOnly date, IReadOnlyList<ReconciliationResult> results, CancellationToken ct)
    {
        EnsureTransaction();

        // The DELETE runs now, not in SaveChanges. Without a transaction, a failed save would lose the old results.
        await db.ReconciliationResults.Where(r => r.Date == date).ExecuteDeleteAsync(ct);
        AddInOrder(results);
    }

    public async Task ReplaceAsync(
        DateOnly date, string reference, IReadOnlyList<ReconciliationResult> results, CancellationToken ct)
    {
        EnsureTransaction();
        await db.ReconciliationResults.Where(r => r.Date == date && r.ExternalReference == reference).ExecuteDeleteAsync(ct);
        AddInOrder(results);
    }

    // Read-only: the results are shown, never changed in place.
    public async Task<IReadOnlyList<ReconciliationResult>> GetPageAsync(DateOnly date, int skip, int take, CancellationToken ct) =>
        await db.ReconciliationResults
            .AsNoTracking()
            .Where(r => r.Date == date)
            .OrderBy(r => r.ExternalReference)
            .ThenBy(r => EF.Property<int>(r, ReconciliationResultConfiguration.Position))
            .Skip(skip)
            .Take(take)
            .ToListAsync(ct);

    public async Task<IReadOnlyDictionary<ReconciliationStatus, int>> CountByStatusAsync(DateOnly date, CancellationToken ct) =>
        await db.ReconciliationResults
            .Where(r => r.Date == date)
            .GroupBy(r => r.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Status, g => g.Count, ct);

    private void EnsureTransaction()
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Replacing reconciliation results requires an open transaction.");
        }
    }

    // The position counts inside each reference, so replacing one reference never renumbers the others. It is part of
    // the key, so it is set before the entry starts being tracked: Add would track every result with position 0.
    private void AddInOrder(IReadOnlyList<ReconciliationResult> results)
    {
        foreach (var group in results.GroupBy(r => r.ExternalReference, StringComparer.Ordinal))
        {
            var position = 0;
            foreach (var result in group)
            {
                var entry = db.Entry(result);
                entry.Property(ReconciliationResultConfiguration.Position).CurrentValue = position++;
                entry.State = EntityState.Added;
            }
        }
    }
}
