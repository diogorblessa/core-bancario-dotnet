using CoreBanking.Ledger.Application.Abstractions;

namespace CoreBanking.Ledger.Application.Queries;

// The same item as the list, for who already has the id: a link to the customer's screen, for example.
public sealed class GetCustomerHandler(ICustomerRepository customers)
{
    public async Task<CustomerListItem> HandleAsync(GetCustomerQuery query, CancellationToken ct)
    {
        var customer = await customers.GetWithAccountAsync(query.CustomerId, ct)
            ?? throw new NotFoundException("Customer", query.CustomerId);

        return CustomerListItem.From(customer);
    }
}
