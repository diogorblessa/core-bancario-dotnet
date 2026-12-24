using CoreBanking.Reconciliation.Application.Abstractions;
using CoreBanking.Reconciliation.Application.Reconciliations;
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

    // The position counts inside each reference, over the whole date, before the filter.
    public Task<IReadOnlyList<ReconciliationItemView>> GetPageAsync(
        DateOnly date, IReadOnlyCollection<ReconciliationStatus> statuses, int skip, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ReconciliationItemView>>((_results.GetValueOrDefault(date) ?? [])
            .GroupBy(r => r.ExternalReference, StringComparer.Ordinal)
            .SelectMany(group => group.Select(ReconciliationItemView.From))
            .Where(i => statuses.Count == 0 || statuses.Contains(i.Status))
            .Skip(skip)
            .Take(take)
            .ToList());

    public Task<IReadOnlyDictionary<ReconciliationStatus, int>> CountByStatusAsync(DateOnly date, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<ReconciliationStatus, int>>(
            (_results.GetValueOrDefault(date) ?? []).GroupBy(r => r.Status).ToDictionary(g => g.Key, g => g.Count()));

    // For the tests: every result of the date, in order.
    public Task<IReadOnlyList<ReconciliationResult>> GetAsync(DateOnly date, CancellationToken ct) =>
        Task.FromResult(_results.GetValueOrDefault(date) ?? []);
}
