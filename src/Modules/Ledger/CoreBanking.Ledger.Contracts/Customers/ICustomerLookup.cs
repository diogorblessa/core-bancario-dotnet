namespace CoreBanking.Ledger.Contracts.Customers;

public interface ICustomerLookup
{
    // Unknown ids are left out of the result.
    Task<IReadOnlyList<CustomerSummary>> GetAsync(IReadOnlyCollection<Guid> customerIds, CancellationToken ct);
}
