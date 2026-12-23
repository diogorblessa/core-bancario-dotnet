using CoreBanking.Ledger.Contracts.Customers;
using CoreBanking.Ledger.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;

namespace CoreBanking.Ledger.Infrastructure.Customers;

internal sealed class LedgerCustomerLookup(LedgerDbContext db) : ICustomerLookup
{
    // Each customer has one account, opened at registration.
    public async Task<IReadOnlyList<CustomerSummary>> GetAsync(
        IReadOnlyCollection<Guid> customerIds, CancellationToken ct) =>
        await db.Customers
            .Where(c => customerIds.Contains(c.Id))
            .Join(
                db.Accounts,
                c => c.Id,
                a => a.CustomerId,
                (c, a) => new CustomerSummary(c.Id, c.Name, c.Document.Value, a.Code))
            .ToListAsync(ct);
}
