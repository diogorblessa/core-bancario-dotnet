using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Domain.Customers;

namespace CoreBanking.Ledger.Application.Tests.Fakes;

public sealed class InMemoryCustomerRepository : ICustomerRepository
{
    private int _lastNumber;

    public List<Customer> Customers { get; } = [];

    public void Add(Customer customer) => Customers.Add(customer);

    public Task<bool> ExistsByDocumentAsync(CpfNumber document, CancellationToken ct) =>
        Task.FromResult(Customers.Any(c => c.Document == document));

    public Task<int> NextCustomerNumberAsync(CancellationToken ct) => Task.FromResult(++_lastNumber);

    // What the SQL join would return. The accounts live in another fake, so the tests fill this list themselves.
    public List<CustomerWithAccount> WithAccounts { get; } = [];

    public Task<CustomerWithAccount?> GetWithAccountAsync(Guid customerId, CancellationToken ct) =>
        Task.FromResult(WithAccounts.SingleOrDefault(c => c.CustomerId == customerId));

    public Task<(int TotalItems, IReadOnlyList<CustomerWithAccount> Items)> SearchAsync(
        string? nameContains, int skip, int take, CancellationToken ct)
    {
        var matches = WithAccounts
            .Where(c => c.Name.Contains(nameContains ?? string.Empty, StringComparison.OrdinalIgnoreCase))
            .OrderBy(c => c.Name, StringComparer.Ordinal)
            .ThenBy(c => c.CustomerId)
            .ToList();

        return Task.FromResult<(int, IReadOnlyList<CustomerWithAccount>)>(
            (matches.Count, matches.Skip(skip).Take(take).ToList()));
    }
}
