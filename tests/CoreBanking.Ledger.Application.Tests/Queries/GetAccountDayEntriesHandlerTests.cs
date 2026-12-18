using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Application.Queries;
using CoreBanking.Ledger.Application.Tests.Postings;
using CoreBanking.Ledger.Domain;
using CoreBanking.Ledger.Domain.Accounts;

namespace CoreBanking.Ledger.Application.Tests.Queries;

public class GetAccountDayEntriesHandlerTests
{
    private readonly PostingTestContext _ctx = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private GetAccountDayEntriesHandler Handler() => new(_ctx.Accounts, _ctx.Entries);

    [Fact]
    public async Task UnknownCode_ThrowsNotFound()
    {
        var ex = await Assert.ThrowsAsync<NotFoundException>(
            () => Handler().HandleAsync(new GetAccountDayEntriesQuery("9.9.9", PostingTestContext.Today), Ct));

        Assert.Equal("Account", ex.Resource);
        Assert.Equal("9.9.9", ex.Key);
    }

    // Customer codes are sequential and easy to guess, unlike the account id, so only internal accounts are served.
    [Fact]
    public async Task CustomerAccountCode_ThrowsNotFound()
    {
        var customer = _ctx.OpenCustomerAccount("4.1.1.000001");
        await _ctx.DepositAsync(customer, 100m, PostingTestContext.Today);

        var ex = await Assert.ThrowsAsync<NotFoundException>(
            () => Handler().HandleAsync(new GetAccountDayEntriesQuery(customer.Code, PostingTestContext.Today), Ct));

        Assert.Equal(customer.Code, ex.Key);
    }

    [Fact]
    public async Task InvalidPageSize_Throws()
    {
        var query = new GetAccountDayEntriesQuery(
            ChartOfAccounts.SettlementAccount, PostingTestContext.Today, Page: 1, PageSize: 201);

        var ex = await Assert.ThrowsAsync<DomainException>(() => Handler().HandleAsync(query, Ct));

        Assert.Equal("query.invalid_page_size", ex.Code);
    }

    [Fact]
    public async Task ReturnsOnlyLinesOfThatDate_WithExternalReference()
    {
        var customer = _ctx.OpenCustomerAccount("4.1.1.000001");
        var today = await _ctx.DepositAsync(customer, 100m, PostingTestContext.Today);
        await _ctx.DepositAsync(customer, 50m, PostingTestContext.Today.AddDays(-1));

        var lines = await Handler().HandleAsync(
            new GetAccountDayEntriesQuery(ChartOfAccounts.SettlementAccount, PostingTestContext.Today), Ct);

        var line = Assert.Single(lines);
        Assert.Equal(
            new AccountDayEntry(today.JournalEntryId, "DEP-001", PostingTestContext.Today, PostingSide.Debit, 100m),
            line);
    }
}
