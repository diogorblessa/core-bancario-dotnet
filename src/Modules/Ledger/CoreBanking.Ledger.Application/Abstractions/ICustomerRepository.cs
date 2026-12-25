using CoreBanking.Ledger.Domain.Customers;

namespace CoreBanking.Ledger.Application.Abstractions;

public interface ICustomerRepository
{
    void Add(Customer customer);

    Task<bool> ExistsByDocumentAsync(CpfNumber document, CancellationToken ct);

    Task<int> NextCustomerNumberAsync(CancellationToken ct);

    Task<CustomerWithAccount?> GetWithAccountAsync(Guid customerId, CancellationToken ct);

    // Ordered by name and then by id. The search ignores case and accents; null or blank matches everyone.
    Task<(int TotalItems, IReadOnlyList<CustomerWithAccount> Items)> SearchAsync(
        string? nameContains, int skip, int take, CancellationToken ct);
}
