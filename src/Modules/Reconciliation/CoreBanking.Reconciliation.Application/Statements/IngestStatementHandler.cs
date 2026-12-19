using CoreBanking.Reconciliation.Application.Abstractions;
using CoreBanking.Reconciliation.Application.Reconciliations;
using CoreBanking.Reconciliation.Domain.Statements;

namespace CoreBanking.Reconciliation.Application.Statements;

// Stores the bank's statement of one date and reconciles it. Sending a date again replaces its statement,
// so a retry is harmless. Runs inside the caller's transaction.
public sealed class IngestStatementHandler(
    IStatementRepository statements,
    IUnitOfWork unitOfWork,
    TimeProvider time,
    IReconciliationLock reconciliationLock,
    RunReconciliationHandler reconciliation)
{
    public async Task HandleAsync(IngestStatementCommand command, CancellationToken ct)
    {
        // Parsing throws before anything is written, so a rejected file keeps the previous statement.
        var lines = StatementCsvParser.Parse(command.Csv, command.Date);
        var statement = Statement.Create(command.Date, time.GetUtcNow(), lines);

        // Locked before writing: a ledger item of this date arriving now waits, and the next run sees it.
        await reconciliationLock.AcquireAsync(command.Date, ct);
        await statements.ReplaceAsync(statement, ct);

        // Saved first, because the run reads the statement back from the database.
        await unitOfWork.SaveChangesAsync(ct);
        await reconciliation.HandleAsync(command.Date, ct);
        await unitOfWork.SaveChangesAsync(ct);
    }
}
