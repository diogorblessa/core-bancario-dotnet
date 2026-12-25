using CoreBanking.Ledger.Domain;
using CoreBanking.Ledger.Domain.Accounts;
using CoreBanking.Ledger.IntegrationTests.Infrastructure;

namespace CoreBanking.Ledger.IntegrationTests.Persistence;

[Collection(SqlServerCollection.Name)]
public sealed class JournalEntryPersistenceTests(SqlServerFixture fixture)
{
    private static readonly DateOnly Today = LedgerClock.Today(TimeProvider.System);

    [Fact]
    public async Task SaveEntry_PersistsPostingsAndBalance()
    {
        var ct = TestContext.Current.CancellationToken;
        Guid accountId;
        Guid entryId;

        await using (var scope = fixture.CreateScope())
        {
            accountId = (await scope.CreateCustomerAsync(ct)).AccountId;
            entryId = (await scope.DepositAsync(accountId, 100m, Today, ct)).JournalEntryId;
        }

        await using var reader = fixture.CreateScope();
        var entry = await reader.Entries.GetByIdAsync(entryId, ct);
        var account = await reader.Accounts.GetByIdAsync(accountId, ct);

        Assert.NotNull(entry);
        Assert.Equal(2, entry.Postings.Count);
        Assert.Equal("EXT-TEST", entry.ExternalReference);
        Assert.Contains(entry.Postings, p => p.AccountId == accountId && p.Side == PostingSide.Credit && p.Amount == Money.Of(100m));
        Assert.Equal(Money.Of(100m), account!.CurrentBalance);
    }

    [Fact]
    public async Task DuplicateReversal_ThrowsAlreadyReversed()
    {
        var ct = TestContext.Current.CancellationToken;
        Guid entryId;

        await using (var setup = fixture.CreateScope())
        {
            var accountId = (await setup.CreateCustomerAsync(ct)).AccountId;
            entryId = (await setup.DepositAsync(accountId, 100m, Today, ct)).JournalEntryId;
        }

        // Both requests passed the HasReversalAsync check before either saved; only the unique index stops the second.
        await using var first = fixture.CreateScope();
        await using var second = fixture.CreateScope();
        var firstOriginal = await first.Entries.GetByIdAsync(entryId, ct);
        var secondOriginal = await second.Entries.GetByIdAsync(entryId, ct);
        first.Entries.Add(firstOriginal!.CreateReversal(Today, DateTimeOffset.UtcNow));
        second.Entries.Add(secondOriginal!.CreateReversal(Today, DateTimeOffset.UtcNow));

        await first.UnitOfWork.SaveChangesAsync(ct);
        var ex = await Assert.ThrowsAsync<DomainException>(() => second.UnitOfWork.SaveChangesAsync(ct));

        Assert.Equal("entry.already_reversed", ex.Code);
    }

    [Fact]
    public async Task PostingTotals_RespectsAsOf()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var scope = fixture.CreateScope();
        var accountId = (await scope.CreateCustomerAsync(ct)).AccountId;
        await scope.DepositAsync(accountId, 100m, Today.AddDays(-1), ct);
        await scope.DepositAsync(accountId, 50m, Today, ct);

        var yesterday = await scope.Accounts.GetPostingTotalsAsync(accountId, Today.AddDays(-1), ct);
        var today = await scope.Accounts.GetPostingTotalsAsync(accountId, Today, ct);

        Assert.Equal(Money.Of(100m), yesterday.Credits);
        Assert.Equal(Money.Zero, yesterday.Debits);
        Assert.Equal(Money.Of(150m), today.Credits);
    }

    [Fact]
    public async Task Statement_ReturnsAccountLinesInBookingOrder()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var scope = fixture.CreateScope();
        var accountId = (await scope.CreateCustomerAsync(ct)).AccountId;
        var later = await scope.DepositAsync(accountId, 50m, Today, ct);
        var earlier = await scope.DepositAsync(accountId, 100m, Today.AddDays(-1), ct);

        var (totalItems, lines) = await scope.Entries.GetStatementAsync(accountId, asOf: null, page: 1, pageSize: 50, ct);

        Assert.Equal(2, totalItems);
        Assert.Equal([earlier.JournalEntryId, later.JournalEntryId], lines.Select(l => l.JournalEntryId));
        Assert.Equal([100m, 50m], lines.Select(l => l.Amount));
        Assert.All(lines, l => Assert.Equal(PostingSide.Credit, l.Side));
        Assert.All(lines, l => Assert.Equal("Depósito", l.Description));
    }

    [Fact]
    public async Task Statement_AsOf_CountsAndPagesOnlyUpToTheDate()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var scope = fixture.CreateScope();
        var accountId = (await scope.CreateCustomerAsync(ct)).AccountId;
        await scope.DepositAsync(accountId, 10m, Today.AddDays(-2), ct);
        var onTheDate = await scope.DepositAsync(accountId, 20m, Today.AddDays(-1), ct);
        await scope.DepositAsync(accountId, 30m, Today, ct);

        var (totalItems, lines) = await scope.Entries.GetStatementAsync(accountId, Today.AddDays(-1), page: 2, pageSize: 1, ct);

        Assert.Equal(2, totalItems);
        Assert.Equal([onTheDate.JournalEntryId], lines.Select(l => l.JournalEntryId));
    }
}
