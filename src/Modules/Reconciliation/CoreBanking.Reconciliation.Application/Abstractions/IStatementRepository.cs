using CoreBanking.Reconciliation.Domain.Statements;

namespace CoreBanking.Reconciliation.Application.Abstractions;

public interface IStatementRepository
{
    Task<Statement?> GetAsync(DateOnly date, CancellationToken ct);

    // The statement of the date with only the lines of one reference, or null when the date has no statement.
    Task<Statement?> GetForReferenceAsync(DateOnly date, string reference, CancellationToken ct);

    // Deletes the statement of the same date, lines included, and adds this one.
    Task ReplaceAsync(Statement statement, CancellationToken ct);
}
