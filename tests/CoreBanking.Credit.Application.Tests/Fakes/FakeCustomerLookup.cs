using CoreBanking.Ledger.Contracts.Customers;

namespace CoreBanking.Credit.Application.Tests.Fakes;

public sealed class FakeCustomerLookup(params CustomerSummary[] customers) : ICustomerLookup
{
    public Task<IReadOnlyList<CustomerSummary>> GetAsync(IReadOnlyCollection<Guid> customerIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<CustomerSummary>>([.. customers.Where(c => customerIds.Contains(c.Id))]);
}
