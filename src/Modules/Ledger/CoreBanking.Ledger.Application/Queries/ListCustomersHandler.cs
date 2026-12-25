using CoreBanking.Ledger.Application.Abstractions;

namespace CoreBanking.Ledger.Application.Queries;

// Finds the account id that the balance and statement queries ask for.
public sealed class ListCustomersHandler(ICustomerRepository customers)
{
    public async Task<CustomerListView> HandleAsync(ListCustomersQuery query, CancellationToken ct)
    {
        Paging.EnsureValid(query.Page, query.PageSize);

        var (totalItems, found) = await customers.SearchAsync(
            query.Search, (query.Page - 1) * query.PageSize, query.PageSize, ct);

        var items = found.Select(CustomerListItem.From).ToList();

        return new CustomerListView(totalItems, items);
    }
}
