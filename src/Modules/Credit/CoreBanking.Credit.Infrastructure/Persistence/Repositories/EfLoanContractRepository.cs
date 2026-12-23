using CoreBanking.Credit.Application.Abstractions;
using CoreBanking.Credit.Domain.Loans;

using Microsoft.EntityFrameworkCore;

namespace CoreBanking.Credit.Infrastructure.Persistence.Repositories;

// The installments are owned by the contract, so EF Core loads them in the same query.
internal sealed class EfLoanContractRepository(CreditDbContext db) : ILoanContractRepository
{
    public Task<LoanContract?> GetAsync(Guid id, CancellationToken ct) =>
        db.LoanContracts.SingleOrDefaultAsync(c => c.Id == id, ct);

    public Task<LoanContract?> FindByRequestKeyAsync(string key, CancellationToken ct) =>
        db.LoanContracts.SingleOrDefaultAsync(c => c.RequestKey == key, ct);

    public async Task<IReadOnlyList<LoanContract>> GetWithPendingPostingsAsync(CancellationToken ct) =>
        await db.LoanContracts
            .AsNoTracking()
            .Where(c => c.Status == LoanStatus.PendingGrant
                || c.Installments.Any(i => i.Status == InstallmentStatus.PendingPosting))
            .ToListAsync(ct);

    // The same rule as LoanContract.OutstandingAt(asOf) > 0, written for SQL so the paging counts only these contracts.
    public async Task<IReadOnlyList<LoanContract>> GetOutstandingAsync(
        DateOnly asOf, int page, int pageSize, CancellationToken ct) =>
        await db.LoanContracts
            .AsNoTracking()
            .Where(c => c.GrantDate <= asOf && c.Installments.Any(i => i.PaidOn == null || i.PaidOn > asOf))
            .OrderBy(c => c.GrantDate)
            .ThenBy(c => c.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

    public void Add(LoanContract contract) => db.LoanContracts.Add(contract);
}
