using CoreBanking.Reconciliation.Application.Statements;
using CoreBanking.Reconciliation.Application.Tests.Fakes;

using Microsoft.Extensions.Time.Testing;

namespace CoreBanking.Reconciliation.Application.Tests.Statements;

public class IngestStatementHandlerTests
{
    private const string Header = "external_reference,date,amount";
    private static readonly DateOnly Date = new(2026, 12, 18);

    private readonly InMemoryStatementRepository _statements = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 19, 9, 0, 0, TimeSpan.Zero));
    private readonly IngestStatementHandler _handler;

    public IngestStatementHandlerTests() => _handler = new IngestStatementHandler(_statements, _unitOfWork, _time);

    [Fact]
    public async Task ValidCsv_StoresStatementAndSaves()
    {
        await IngestAsync(Header, "DEP-1,2026-12-18,100.00");

        var statement = await _statements.GetAsync(Date, TestContext.Current.CancellationToken);
        Assert.NotNull(statement);
        Assert.Equal(_time.GetUtcNow(), statement.UploadedAt);
        Assert.Equal("DEP-1", Assert.Single(statement.Lines).ExternalReference);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Reupload_ReplacesPreviousStatement()
    {
        await IngestAsync(Header, "DEP-1,2026-12-18,100.00", "DEP-2,2026-12-18,50.00");
        await IngestAsync(Header, "DEP-3,2026-12-18,30.00");

        var statement = await _statements.GetAsync(Date, TestContext.Current.CancellationToken);
        Assert.NotNull(statement);
        Assert.Equal("DEP-3", Assert.Single(statement.Lines).ExternalReference);
    }

    [Fact]
    public async Task RejectedCsv_KeepsPreviousStatementAndDoesNotSave()
    {
        await IngestAsync(Header, "DEP-1,2026-12-18,100.00");

        await Assert.ThrowsAsync<StatementRejectedException>(() => IngestAsync(Header, "DEP-2,2026-12-18,abc"));

        var statement = await _statements.GetAsync(Date, TestContext.Current.CancellationToken);
        Assert.NotNull(statement);
        Assert.Equal("DEP-1", Assert.Single(statement.Lines).ExternalReference);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    private Task IngestAsync(params string[] fileLines) =>
        _handler.HandleAsync(
            new IngestStatementCommand(Date, new StringReader(string.Join("\n", fileLines))),
            TestContext.Current.CancellationToken);
}
