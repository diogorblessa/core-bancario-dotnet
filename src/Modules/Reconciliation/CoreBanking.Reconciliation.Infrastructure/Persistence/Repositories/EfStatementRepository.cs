using CoreBanking.Reconciliation.Application.Abstractions;
using CoreBanking.Reconciliation.Domain.Statements;

using Microsoft.EntityFrameworkCore;

namespace CoreBanking.Reconciliation.Infrastructure.Persistence.Repositories;

internal sealed class EfStatementRepository(ReconciliationDbContext db) : IStatementRepository
{
    // The lines are owned by the statement, so EF Core loads them in the same query.
    public Task<Statement?> GetAsync(DateOnly date, CancellationToken ct) =>
        db.Statements.SingleOrDefaultAsync(s => s.Date == date, ct);

    public async Task ReplaceAsync(Statement statement, CancellationToken ct)
    {
        // The DELETE runs now, not in SaveChanges. Without a transaction, a failed save would lose the old statement.
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Replacing a statement requires an open transaction.");
        }

        // The lines go too: their foreign key deletes in cascade.
        await db.Statements.Where(s => s.Date == statement.Date).ExecuteDeleteAsync(ct);
        db.Statements.Add(statement);
    }
}
