using CoreBanking.Reconciliation.Application.Reconciliations;
using CoreBanking.Reconciliation.Application.Tests.Fakes;
using CoreBanking.Reconciliation.Domain.LedgerItems;
using CoreBanking.Reconciliation.Domain.Matching;
using CoreBanking.Reconciliation.Domain.Statements;

namespace CoreBanking.Reconciliation.Application.Tests.Reconciliations;

public class RunReconciliationHandlerTests
{
    private static readonly DateOnly Date = new(2026, 12, 18);
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    private readonly InMemoryStatementRepository _statements = new();
    private readonly InMemoryLedgerItemRepository _items = new();
    private readonly InMemoryReconciliationResultRepository _results = new();
    private readonly FakeReconciliationLock _lock = new();
    private readonly RunReconciliationHandler _handler;

    public RunReconciliationHandlerTests() =>
        _handler = new RunReconciliationHandler(_statements, _items, _results, _lock);

    [Fact]
    public async Task Run_WithoutStatement_DoesNothing()
    {
        _items.Add(LedgerItem.Create(Guid.NewGuid(), "DEP-1", Date, Now, 100m));

        await _handler.HandleAsync(Date, TestContext.Current.CancellationToken);

        Assert.Equal(0, _results.ReplaceCount);
    }

    [Fact]
    public async Task Run_ReplacesPreviousResults()
    {
        var ct = TestContext.Current.CancellationToken;
        var old = new ReconciliationResult(Date, "OLD", ReconciliationStatus.MissingInLedger, null, null, 5m);
        await _results.ReplaceAsync(Date, [old], ct);

        var journalEntryId = Guid.NewGuid();
        _items.Add(LedgerItem.Create(journalEntryId, "DEP-1", Date, Now, 100m));
        await _statements.ReplaceAsync(Statement.Create(Date, Now, [new StatementLine(2, "DEP-1", Date, 100m)]), ct);

        await _handler.HandleAsync(Date, ct);

        var result = Assert.Single(await _results.GetAsync(Date, ct));
        Assert.Equal(ReconciliationStatus.Matched, result.Status);
        Assert.Equal(journalEntryId, result.JournalEntryId);
        Assert.Equal([Date], _lock.AcquiredDates);
    }
}
