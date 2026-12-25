using CoreBanking.Ledger.Application.Abstractions;

namespace CoreBanking.Ledger.Application.Queries;

// Finds the account id that the balance and statement queries ask for. The full CPF stops here: only the mask leaves.
public sealed class ListCustomersHandler(ICustomerRepository customers)
{
    public async Task<CustomerListView> HandleAsync(ListCustomersQuery query, CancellationToken ct)
    {
        Paging.EnsureValid(query.Page, query.PageSize);

        var (totalItems, found) = await customers.SearchAsync(
            query.Search, (query.Page - 1) * query.PageSize, query.PageSize, ct);

        var items = found
            .Select(c => new CustomerListItem(
                c.CustomerId, c.Name, c.Document.Masked(), c.AccountId, c.AccountCode, c.AccountStatus))
            .ToList();

        return new CustomerListView(totalItems, items);
    }
}
