using CoreBanking.Credit.Application.Abstractions;
using CoreBanking.Ledger.Contracts.Customers;

namespace CoreBanking.Credit.Application.Loans;

// The contracts with something left to pay on asOf, with the customer's name and CPF from the ledger.
public sealed class GetLoansHandler(ILoanContractRepository contracts, ICustomerLookup customers)
{
    public async Task<IReadOnlyList<LoanPositionView>> HandleAsync(GetLoansQuery query, CancellationToken ct)
    {
        Paging.EnsureValid(query.Page, query.PageSize);

        var page = await contracts.GetOutstandingAsync(query.AsOf, query.Page, query.PageSize, ct);

        // One lookup for the whole page. Customers are never deleted, so every contract finds its own.
        var found = (await customers.GetAsync([.. page.Select(c => c.CustomerId).Distinct()], ct))
            .ToDictionary(c => c.Id);

        return [.. page.Select(c => LoanPositionView.From(c, found[c.CustomerId], query.AsOf))];
    }
}
