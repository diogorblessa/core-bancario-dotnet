using CoreBanking.Reconciliation.Application.Abstractions;
using CoreBanking.Reconciliation.Application.Reconciliations;
using CoreBanking.Reconciliation.Application.Tests.Fakes;
using CoreBanking.Reconciliation.Domain;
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
            () => _handler.HandleAsync(Date, [], 1, 50, TestContext.Current.CancellationToken));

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

        var view = await _handler.HandleAsync(Date, [], 1, 50, ct);

        Assert.Equal(Date, view.Date);
        Assert.Equal(UploadedAt, view.StatementUploadedAt);
        Assert.Equal(1, view.Summary[ReconciliationStatus.Matched]);
        Assert.Equal(0, view.Summary[ReconciliationStatus.AmountMismatch]);
        Assert.Equal(0, view.Summary[ReconciliationStatus.MissingInLedger]);
        Assert.Equal(0, view.Summary[ReconciliationStatus.MissingInStatement]);
        Assert.Equal([ReconciliationItemView.From(matched, position: 0)], view.Items);
    }

    // The summary and the total count every result of the date; the items are only the requested page.
    [Fact]
    public async Task Get_ReturnsTheRequestedPage_SummaryCountsAll()
    {
        var ct = TestContext.Current.CancellationToken;
        await _statements.ReplaceAsync(Statement.Create(Date, UploadedAt, []), ct);
        ReconciliationResult[] all =
        [
            new(Date, "A", ReconciliationStatus.MissingInLedger, null, null, 1m),
            new(Date, "B", ReconciliationStatus.MissingInLedger, null, null, 2m),
            new(Date, "C", ReconciliationStatus.MissingInLedger, null, null, 3m),
        ];
        await _results.ReplaceAsync(Date, all, ct);

        var view = await _handler.HandleAsync(Date, [], 2, 2, ct);

        Assert.Equal(3, view.Summary[ReconciliationStatus.MissingInLedger]);
        Assert.Equal(3, view.TotalItems);
        Assert.Equal(2, view.Page);
        Assert.Equal(2, view.PageSize);
        Assert.Equal([ReconciliationItemView.From(all[2], position: 0)], view.Items);
    }

    // The summary feeds the screen's tabs, so it always counts the whole date.
    [Fact]
    public async Task Handle_WithStatuses_FiltersItemsAndTotalButNotSummary()
    {
        var ct = TestContext.Current.CancellationToken;
        await SaveOneOfEachStatusAsync(ct);

        var view = await _handler.HandleAsync(
            Date, [ReconciliationStatus.AmountMismatch, ReconciliationStatus.MissingInLedger], 1, 50, ct);

        Assert.Equal(["B", "C"], view.Items.Select(i => i.ExternalReference));
        Assert.Equal(2, view.TotalItems);
        Assert.All(Enum.GetValues<ReconciliationStatus>(), status => Assert.Equal(1, view.Summary[status]));
    }

    [Fact]
    public async Task Handle_WithoutStatuses_ReturnsAll()
    {
        var ct = TestContext.Current.CancellationToken;
        await SaveOneOfEachStatusAsync(ct);

        var view = await _handler.HandleAsync(Date, [], 1, 50, ct);

        Assert.Equal(["A", "B", "C", "D"], view.Items.Select(i => i.ExternalReference));
        Assert.Equal(4, view.TotalItems);
    }

    [Theory]
    [InlineData(0, 50, "query.invalid_page")]
    [InlineData(1, 0, "query.invalid_page_size")]
    [InlineData(1, 201, "query.invalid_page_size")]
    [InlineData(int.MaxValue, 200, "query.invalid_page")]
    public async Task Get_InvalidPaging_Throws(int page, int pageSize, string code)
    {
        var ct = TestContext.Current.CancellationToken;
        await _statements.ReplaceAsync(Statement.Create(Date, UploadedAt, []), ct);

        var ex = await Assert.ThrowsAsync<ReconciliationException>(() => _handler.HandleAsync(Date, [], page, pageSize, ct));

        Assert.Equal(code, ex.Code);
    }

    private async Task SaveOneOfEachStatusAsync(CancellationToken ct)
    {
        await _statements.ReplaceAsync(Statement.Create(Date, UploadedAt, []), ct);
        ReconciliationResult[] results =
        [
            new(Date, "A", ReconciliationStatus.Matched, Guid.NewGuid(), 10m, 10m),
            new(Date, "B", ReconciliationStatus.AmountMismatch, Guid.NewGuid(), 200m, 201m),
            new(Date, "C", ReconciliationStatus.MissingInLedger, null, null, 50m),
            new(Date, "D", ReconciliationStatus.MissingInStatement, Guid.NewGuid(), 300m, null),
        ];
        await _results.ReplaceAsync(Date, results, ct);
    }
}
