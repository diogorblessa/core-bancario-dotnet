using CoreBanking.Reconciliation.Domain.Statements;

namespace CoreBanking.Reconciliation.Application.Abstractions;

public interface IStatementRepository
{
    Task<Statement?> GetAsync(DateOnly date, CancellationToken ct);

    // Deletes the statement of the same date, lines included, and adds this one.
    Task ReplaceAsync(Statement statement, CancellationToken ct);
}
