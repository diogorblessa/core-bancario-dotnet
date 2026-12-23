using CoreBanking.Credit.Domain.Loans;
using CoreBanking.Ledger.Contracts.Customers;

namespace CoreBanking.Credit.Application.Loans;

// A contract as it stood on asOf: what was still to pay, split by days until due.
public sealed record LoanPositionView(
    Guid ContractId,
    Guid CustomerId,
    string CustomerName,
    string CustomerDocument,
    decimal Principal,
    DateOnly GrantDate,
    decimal Outstanding,
    decimal DueUpTo90Days,
    decimal DueOver90Days,
    decimal Overdue)
{
    // Only for granted contracts, which always have a GrantDate.
    public static LoanPositionView From(LoanContract contract, CustomerSummary customer, DateOnly asOf)
    {
        var aging = contract.AgingAt(asOf);

        return new LoanPositionView(
            contract.Id,
            customer.Id,
            customer.Name,
            customer.Document,
            contract.Principal,
            contract.GrantDate!.Value,
            aging.Total,
            aging.DueUpTo90Days,
            aging.DueOver90Days,
            aging.Overdue);
    }
}
