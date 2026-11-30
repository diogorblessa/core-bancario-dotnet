using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Domain.Customers;

using Microsoft.EntityFrameworkCore;

namespace CoreBanking.Ledger.Infrastructure.Persistence.Repositories;

internal sealed class EfCustomerRepository(LedgerDbContext db) : ICustomerRepository
{
    public void Add(Customer customer) => db.Customers.Add(customer);

    public Task<bool> ExistsByDocumentAsync(CpfNumber document, CancellationToken ct) =>
        db.Customers.AnyAsync(c => c.Document == document, ct);

    // The SEQUENCE hands out each number once, even to simultaneous requests.
    // A number taken by a request that later fails is skipped, so gaps are expected.
    // ToListAsync keeps the SQL as written: NEXT VALUE FOR is not allowed inside the subquery EF would add.
    public async Task<int> NextCustomerNumberAsync(CancellationToken ct)
    {
        var numbers = await db.Database
            .SqlQuery<int>($"SELECT NEXT VALUE FOR ledger.CustomerNumbers AS Value")
            .ToListAsync(ct);

        return numbers.Single();
    }
}
