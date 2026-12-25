using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Application.Queries;
using CoreBanking.Ledger.Application.Tests.Fakes;
using CoreBanking.Ledger.Domain.Accounts;
using CoreBanking.Ledger.Domain.Customers;

namespace CoreBanking.Ledger.Application.Tests.Queries;

public class GetCustomerHandlerTests
{
    private readonly InMemoryCustomerRepository _customers = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private GetCustomerHandler Handler() => new(_customers);

    [Fact]
    public async Task Handle_ReturnsCustomerWithMaskedDocument()
    {
        var customer = new CustomerWithAccount(
            Guid.NewGuid(), "Ana", CpfNumber.Parse("39053344705"), Guid.NewGuid(), "4.1.1.000001", AccountStatus.Closed);
        _customers.WithAccounts.Add(customer);

        var item = await Handler().HandleAsync(new GetCustomerQuery(customer.CustomerId), Ct);

        Assert.Equal(
            new CustomerListItem(
                customer.CustomerId, "Ana", "***.533.447-**", customer.AccountId, "4.1.1.000001", AccountStatus.Closed),
            item);
    }

    [Fact]
    public async Task Handle_UnknownCustomer_Throws()
    {
        var id = Guid.NewGuid();

        var ex = await Assert.ThrowsAsync<NotFoundException>(() => Handler().HandleAsync(new GetCustomerQuery(id), Ct));

        Assert.Equal("Customer", ex.Resource);
        Assert.Equal(id.ToString(), ex.Key);
    }
}
