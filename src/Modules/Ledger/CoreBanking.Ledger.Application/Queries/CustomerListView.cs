using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Domain.Accounts;

namespace CoreBanking.Ledger.Application.Queries;

// TotalItems counts every customer the search matches, not only the ones on the page.
public sealed record CustomerListView(int TotalItems, IReadOnlyList<CustomerListItem> Items);

// Document is the masked CPF: ***.456.789-**.
public sealed record CustomerListItem(
    Guid CustomerId,
    string Name,
    string Document,
    Guid AccountId,
    string AccountCode,
    AccountStatus AccountStatus)
{
    // The full CPF stops here: only the mask leaves.
    internal static CustomerListItem From(CustomerWithAccount customer) => new(
        customer.CustomerId,
        customer.Name,
        customer.Document.Masked(),
        customer.AccountId,
        customer.AccountCode,
        customer.AccountStatus);
}
