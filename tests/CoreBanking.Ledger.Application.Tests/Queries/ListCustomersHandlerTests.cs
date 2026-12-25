using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Application.Queries;
using CoreBanking.Ledger.Application.Tests.Fakes;
using CoreBanking.Ledger.Domain;
using CoreBanking.Ledger.Domain.Accounts;
using CoreBanking.Ledger.Domain.Customers;

namespace CoreBanking.Ledger.Application.Tests.Queries;

public class ListCustomersHandlerTests
{
    private readonly InMemoryCustomerRepository _customers = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ListCustomersHandler Handler() => new(_customers);

    [Fact]
    public async Task Handle_MasksDocument()
    {
        var customer = AddCustomer("Cliente Fictício", "39053344705");

        var view = await Handler().HandleAsync(new ListCustomersQuery(Search: null, Page: 1, PageSize: 50), Ct);

        var item = Assert.Single(view.Items);
        Assert.Equal(
            new CustomerListItem(
                customer.CustomerId,
                "Cliente Fictício",
                "***.533.447-**",
                customer.AccountId,
                customer.AccountCode,
                AccountStatus.Active),
            item);
    }

    // The total counts every match, not only the ones on the page.
    [Fact]
    public async Task Handle_SecondPage_ReturnsRestAndWholeTotal()
    {
        AddCustomer("Ana", "39053344705");
        AddCustomer("Bruno", "52998224725");
        AddCustomer("Carla", "11144477735");

        var view = await Handler().HandleAsync(new ListCustomersQuery(Search: null, Page: 2, PageSize: 2), Ct);

        Assert.Equal(3, view.TotalItems);
        Assert.Equal(["Carla"], view.Items.Select(i => i.Name));
    }

    [Fact]
    public async Task Handle_InvalidPage_Throws()
    {
        var ex = await Assert.ThrowsAsync<DomainException>(
            () => Handler().HandleAsync(new ListCustomersQuery(Search: null, Page: 0, PageSize: 50), Ct));

        Assert.Equal("query.invalid_page", ex.Code);
    }

    private CustomerWithAccount AddCustomer(string name, string document)
    {
        var customer = new CustomerWithAccount(
            Guid.NewGuid(),
            name,
            CpfNumber.Parse(document),
            Guid.NewGuid(),
            $"4.1.1.{_customers.WithAccounts.Count + 1:D6}",
            AccountStatus.Active);
        _customers.WithAccounts.Add(customer);

        return customer;
    }
}
