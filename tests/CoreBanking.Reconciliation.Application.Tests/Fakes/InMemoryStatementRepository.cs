using CoreBanking.Reconciliation.Application.Abstractions;
using CoreBanking.Reconciliation.Domain.Statements;

namespace CoreBanking.Reconciliation.Application.Tests.Fakes;

public sealed class InMemoryStatementRepository : IStatementRepository
{
    private readonly Dictionary<DateOnly, Statement> _statements = [];

    public Task<Statement?> GetAsync(DateOnly date, CancellationToken ct) =>
        Task.FromResult(_statements.GetValueOrDefault(date));

    public Task<DateTimeOffset?> GetUploadedAtAsync(DateOnly date, CancellationToken ct) =>
        Task.FromResult(_statements.GetValueOrDefault(date)?.UploadedAt);

    public Task<Statement?> GetForReferenceAsync(DateOnly date, string reference, CancellationToken ct) =>
        Task.FromResult(_statements.GetValueOrDefault(date) is { } statement
            ? Statement.Create(
                date,
                statement.UploadedAt,
                statement.Lines.Where(l => string.Equals(l.ExternalReference, reference, StringComparison.Ordinal)).ToList())
            : null);

    public Task ReplaceAsync(Statement statement, CancellationToken ct)
    {
        _statements[statement.Date] = statement;
        return Task.CompletedTask;
    }
}
