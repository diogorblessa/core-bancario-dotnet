using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Application.Queries;
using CoreBanking.Ledger.Application.Tests.Postings;
using CoreBanking.Ledger.Domain;
using CoreBanking.Ledger.Domain.Accounts;

namespace CoreBanking.Ledger.Application.Tests.Queries;

public class GetBalanceByCodeHandlerTests
{
    private readonly PostingTestContext _ctx = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private GetBalanceByCodeHandler Handler() => new(_ctx.Accounts, new GetBalanceHandler(_ctx.Accounts, _ctx.Time));

    [Fact]
    public async Task InternalAccount_ReturnsBalanceAtThatDate()
    {
        var customer = _ctx.OpenCustomerAccount("4.1.1.000001");
        await _ctx.DepositAsync(customer, 100m, new DateOnly(2026, 11, 10));
        await _ctx.DepositAsync(customer, 50m, new DateOnly(2026, 11, 20));

        var view = await Handler().HandleAsync(
            new GetBalanceByCodeQuery(ChartOfAccounts.SettlementAccount, new DateOnly(2026, 11, 15)), Ct);

        Assert.Equal(
            new BalanceView(_ctx.Settlement.Id, ChartOfAccounts.SettlementAccount, new DateOnly(2026, 11, 15), 100m), view);
    }

    [Fact]
    public async Task UnknownCode_ThrowsNotFound()
    {
        var ex = await Assert.ThrowsAsync<NotFoundException>(
            () => Handler().HandleAsync(new GetBalanceByCodeQuery("9.9.9", AsOf: null), Ct));

        Assert.Equal("Account", ex.Resource);
        Assert.Equal("9.9.9", ex.Key);
    }

    [Fact]
    public async Task CustomerAccountCode_ThrowsNotFound()
    {
        var customer = _ctx.OpenCustomerAccount("4.1.1.000001");

        var ex = await Assert.ThrowsAsync<NotFoundException>(
            () => Handler().HandleAsync(new GetBalanceByCodeQuery(customer.Code, AsOf: null), Ct));

        Assert.Equal(customer.Code, ex.Key);
    }

    [Fact]
    public async Task AsOfInFuture_Throws()
    {
        var query = new GetBalanceByCodeQuery(ChartOfAccounts.SettlementAccount, PostingTestContext.Today.AddDays(1));

        var ex = await Assert.ThrowsAsync<DomainException>(() => Handler().HandleAsync(query, Ct));

        Assert.Equal("balance.as_of_in_future", ex.Code);
    }
}
