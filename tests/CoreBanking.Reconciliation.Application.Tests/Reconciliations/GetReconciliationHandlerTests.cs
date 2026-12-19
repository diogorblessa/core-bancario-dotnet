using CoreBanking.Reconciliation.Application.Abstractions;
using CoreBanking.Reconciliation.Application.Reconciliations;
using CoreBanking.Reconciliation.Application.Tests.Fakes;
using CoreBanking.Reconciliation.Domain.Matching;
using CoreBanking.Reconciliation.Domain.Statements;

namespace CoreBanking.Reconciliation.Application.Tests.Reconciliations;

public class GetReconciliationHandlerTests
{
    private static readonly DateOnly Date = new(2026, 12, 18);
    private static readonly DateTimeOffset UploadedAt = new(2026, 12, 19, 9, 0, 0, TimeSpan.Zero);

    private readonly InMemoryStatementRepository _statements = new();
    private readonly InMemoryReconciliationResultRepository _results = new();
    private readonly GetReconciliationHandler _handler;

    public GetReconciliationHandlerTests() => _handler = new GetReconciliationHandler(_statements, _results);

    [Fact]
    public async Task Get_WithoutStatement_ThrowsNotFound()
    {
        var ex = await Assert.ThrowsAsync<NotFoundException>(
            () => _handler.HandleAsync(Date, TestContext.Current.CancellationToken));

        Assert.Equal("Statement", ex.Resource);
        Assert.Equal("2026-12-18", ex.Key);
    }

    [Fact]
    public async Task Get_SummaryHasAllFourStatuses()
    {
        var ct = TestContext.Current.CancellationToken;
        await _statements.ReplaceAsync(Statement.Create(Date, UploadedAt, []), ct);
        var matched = new ReconciliationResult(Date, "DEP-1", ReconciliationStatus.Matched, Guid.NewGuid(), 100m, 100m);
        await _results.ReplaceAsync(Date, [matched], ct);

        var view = await _handler.HandleAsync(Date, ct);

        Assert.Equal(Date, view.Date);
        Assert.Equal(UploadedAt, view.StatementUploadedAt);
        Assert.Equal(1, view.Summary[ReconciliationStatus.Matched]);
        Assert.Equal(0, view.Summary[ReconciliationStatus.AmountMismatch]);
        Assert.Equal(0, view.Summary[ReconciliationStatus.MissingInLedger]);
        Assert.Equal(0, view.Summary[ReconciliationStatus.MissingInStatement]);
        Assert.Equal([matched], view.Items);
    }
}
