using System.Globalization;

using CoreBanking.Reconciliation.Application.Abstractions;
using CoreBanking.Reconciliation.Domain.Matching;

namespace CoreBanking.Reconciliation.Application.Reconciliations;

public sealed class GetReconciliationHandler(IStatementRepository statements, IReconciliationResultRepository results)
{
    public async Task<ReconciliationView> HandleAsync(DateOnly date, CancellationToken ct)
    {
        var statement = await statements.GetAsync(date, ct)
            ?? throw new NotFoundException("Statement", date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

        var items = await results.GetAsync(date, ct);

        // Every status appears, with 0 when no item has it, so a client never checks for a missing key.
        var summary = Enum.GetValues<ReconciliationStatus>()
            .ToDictionary(status => status, status => items.Count(item => item.Status == status));

        return new ReconciliationView(date, statement.UploadedAt, summary, items);
    }
}
