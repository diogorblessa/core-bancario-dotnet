using System.Globalization;

using CoreBanking.Reconciliation.Application.Abstractions;
using CoreBanking.Reconciliation.Domain.Matching;

namespace CoreBanking.Reconciliation.Application.Reconciliations;

public sealed class GetReconciliationHandler(IStatementRepository statements, IReconciliationResultRepository results)
{
    public async Task<ReconciliationView> HandleAsync(DateOnly date, int page, int pageSize, CancellationToken ct)
    {
        Paging.EnsureValid(page, pageSize);

        // Only the upload time: loading the statement would read all of its lines, up to 50,000, for one value.
        var uploadedAt = await statements.GetUploadedAtAsync(date, ct)
            ?? throw new NotFoundException("Statement", date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

        // Counted in the database over the whole date, so the summary does not depend on the page.
        var counts = await results.CountByStatusAsync(date, ct);
        var items = await results.GetPageAsync(date, (page - 1) * pageSize, pageSize, ct);

        // Every status appears, with 0 when no item has it, so a client never checks for a missing key.
        var summary = Enum.GetValues<ReconciliationStatus>()
            .ToDictionary(status => status, status => counts.GetValueOrDefault(status));

        return new ReconciliationView(date, uploadedAt, summary, summary.Values.Sum(), page, pageSize, items);
    }
}
