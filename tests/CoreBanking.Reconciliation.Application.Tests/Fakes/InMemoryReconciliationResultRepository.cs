using CoreBanking.Reconciliation.Application.Abstractions;
using CoreBanking.Reconciliation.Domain.Matching;

namespace CoreBanking.Reconciliation.Application.Tests.Fakes;

public sealed class InMemoryReconciliationResultRepository : IReconciliationResultRepository
{
    private readonly Dictionary<DateOnly, IReadOnlyList<ReconciliationResult>> _results = [];

    public int ReplaceCount { get; private set; }

    public Task ReplaceAsync(DateOnly date, IReadOnlyList<ReconciliationResult> results, CancellationToken ct)
    {
        _results[date] = results;
        ReplaceCount++;
        return Task.CompletedTask;
    }

    // Keeps the order a read from the database gives: by reference, then by position inside the reference.
    public Task ReplaceAsync(DateOnly date, string reference, IReadOnlyList<ReconciliationResult> results, CancellationToken ct)
    {
        _results[date] = (_results.GetValueOrDefault(date) ?? [])
            .Where(r => !string.Equals(r.ExternalReference, reference, StringComparison.Ordinal))
            .Concat(results)
            .OrderBy(r => r.ExternalReference, StringComparer.Ordinal)
            .ToList();
        ReplaceCount++;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ReconciliationResult>> GetAsync(DateOnly date, CancellationToken ct) =>
        Task.FromResult(_results.GetValueOrDefault(date) ?? []);
}
