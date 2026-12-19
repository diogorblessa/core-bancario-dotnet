using CoreBanking.Reconciliation.Domain.Matching;

namespace CoreBanking.Reconciliation.Application.Reconciliations;

public sealed record ReconciliationView(
    DateOnly Date,
    DateTimeOffset StatementUploadedAt,
    IReadOnlyDictionary<ReconciliationStatus, int> Summary,
    IReadOnlyList<ReconciliationResult> Items);
