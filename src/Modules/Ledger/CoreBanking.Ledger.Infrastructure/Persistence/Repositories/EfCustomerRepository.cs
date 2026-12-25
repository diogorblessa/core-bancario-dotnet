using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Domain.Customers;

using Microsoft.EntityFrameworkCore;

namespace CoreBanking.Ledger.Infrastructure.Persistence.Repositories;

internal sealed class EfCustomerRepository(LedgerDbContext db) : ICustomerRepository
{
    // CI: ignores case. AI: ignores accents, so "joao" finds "João". The column's own collation does not.
    private const string SearchCollation = "Latin1_General_100_CI_AI";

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

    public Task<CustomerWithAccount?> GetWithAccountAsync(Guid customerId, CancellationToken ct) => (
        from c in db.Customers
        join a in db.Accounts on c.Id equals a.CustomerId
        where c.Id == customerId
        select new CustomerWithAccount(c.Id, c.Name, c.Document, a.Id, a.Code, a.Status))
        .SingleOrDefaultAsync(ct);

    // The id only breaks ties between equal names, so pages never overlap.
    public async Task<(int TotalItems, IReadOnlyList<CustomerWithAccount> Items)> SearchAsync(
        string? nameContains, int skip, int take, CancellationToken ct)
    {
        // No name is this long, and SQL Server fails on a LIKE pattern above 4,000 characters.
        if (nameContains?.Length > Customer.MaxNameLength)
        {
            return (0, []);
        }

        var customers = string.IsNullOrWhiteSpace(nameContains)
            ? db.Customers
            : db.Customers.Where(c => EF.Functions.Collate(c.Name, SearchCollation).Contains(nameContains));

        var totalItems = await customers.CountAsync(ct);
        var items = await (
            from c in customers
            join a in db.Accounts on c.Id equals a.CustomerId
            orderby c.Name, c.Id
            select new CustomerWithAccount(c.Id, c.Name, c.Document, a.Id, a.Code, a.Status))
            .Skip(skip)
            .Take(take)
            .ToListAsync(ct);

        return (totalItems, items);
    }
}
