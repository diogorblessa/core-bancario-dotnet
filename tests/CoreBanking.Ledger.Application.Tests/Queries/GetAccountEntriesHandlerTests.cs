using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Application.Queries;
using CoreBanking.Ledger.Application.Tests.Postings;
using CoreBanking.Ledger.Domain;

namespace CoreBanking.Ledger.Application.Tests.Queries;

public class GetAccountEntriesHandlerTests
{
    private readonly PostingTestContext _ctx = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private GetAccountEntriesHandler Handler() => new(_ctx.Accounts, _ctx.Entries);

    [Fact]
    public async Task GetEntries_PageSizeAbove200_Throws()
    {
        var customer = _ctx.OpenCustomerAccount("4.1.1.000001");

        var ex = await Assert.ThrowsAsync<DomainException>(
            () => Handler().HandleAsync(new GetAccountEntriesQuery(customer.Id, Page: 1, PageSize: 201), Ct));

        Assert.Equal("query.invalid_page_size", ex.Code);
    }

    [Fact]
    public async Task GetEntries_PageBelowOne_Throws()
    {
        var customer = _ctx.OpenCustomerAccount("4.1.1.000001");

        var ex = await Assert.ThrowsAsync<DomainException>(
            () => Handler().HandleAsync(new GetAccountEntriesQuery(customer.Id, Page: 0), Ct));

        Assert.Equal("query.invalid_page", ex.Code);
    }

    [Fact]
    public async Task GetEntries_UnknownAccount_ThrowsNotFound()
    {
        var unknownId = Guid.NewGuid();

        var ex = await Assert.ThrowsAsync<NotFoundException>(
            () => Handler().HandleAsync(new GetAccountEntriesQuery(unknownId), Ct));

        Assert.Equal(unknownId.ToString(), ex.Key);
    }

    [Fact]
    public async Task GetEntries_ReturnsAccountLinesInBookingOrder()
    {
        var customer = _ctx.OpenCustomerAccount("4.1.1.000001");
        await _ctx.DepositAsync(customer, 50m, new DateOnly(2026, 11, 20));
        await _ctx.DepositAsync(customer, 100m, new DateOnly(2026, 11, 10));

        var statement = await Handler().HandleAsync(new GetAccountEntriesQuery(customer.Id), Ct);

        Assert.Equal([new DateOnly(2026, 11, 10), new DateOnly(2026, 11, 20)], statement.Items.Select(l => l.BookingDate));
        Assert.Equal([100m, 50m], statement.Items.Select(l => l.Amount));
    }

    // The total counts every line up to the date, not only the ones on the page.
    [Fact]
    public async Task GetEntries_AsOf_IgnoresLaterEntriesAndCountsTheRest()
    {
        var customer = _ctx.OpenCustomerAccount("4.1.1.000001");
        await _ctx.DepositAsync(customer, 10m, new DateOnly(2026, 11, 10));
        await _ctx.DepositAsync(customer, 20m, new DateOnly(2026, 11, 15));
        await _ctx.DepositAsync(customer, 30m, new DateOnly(2026, 11, 20));

        var statement = await Handler().HandleAsync(
            new GetAccountEntriesQuery(customer.Id, AsOf: new DateOnly(2026, 11, 15), Page: 2, PageSize: 1), Ct);

        Assert.Equal(2, statement.TotalItems);
        Assert.Equal([20m], statement.Items.Select(l => l.Amount));
    }

    // (page - 1) * pageSize must fit in an int, or the database gets a negative offset.
    [Fact]
    public async Task GetEntries_PageBeyondIntRange_Throws()
    {
        var customer = _ctx.OpenCustomerAccount("4.1.1.000001");

        var ex = await Assert.ThrowsAsync<DomainException>(
            () => Handler().HandleAsync(new GetAccountEntriesQuery(customer.Id, Page: int.MaxValue, PageSize: 200), Ct));

        Assert.Equal("query.invalid_page", ex.Code);
    }
}
