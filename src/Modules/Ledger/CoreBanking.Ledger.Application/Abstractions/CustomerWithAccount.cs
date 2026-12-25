using CoreBanking.Ledger.Domain.Accounts;
using CoreBanking.Ledger.Domain.Customers;

namespace CoreBanking.Ledger.Application.Abstractions;

// A customer and the deposit account opened with it (CreateCustomerHandler): always one of each.
public sealed record CustomerWithAccount(
    Guid CustomerId,
    string Name,
    CpfNumber Document,
    Guid AccountId,
    string AccountCode,
    AccountStatus AccountStatus);
