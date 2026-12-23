using CoreBanking.Credit.Application.Abstractions;
using CoreBanking.Credit.Domain.Loans;

namespace CoreBanking.Credit.Application.Tests.Fakes;

public sealed class InMemoryLoanContractRepository : ILoanContractRepository
{
    public List<LoanContract> Contracts { get; } = [];

    public Task<LoanContract?> GetAsync(Guid id, CancellationToken ct) =>
        Task.FromResult(Contracts.SingleOrDefault(c => c.Id == id));

    public Task<LoanContract?> FindByRequestKeyAsync(string key, CancellationToken ct) =>
        Task.FromResult(Contracts.SingleOrDefault(c => c.RequestKey == key));

    public Task<IReadOnlyList<LoanContract>> GetWithPendingPostingsAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<LoanContract>>([.. Contracts.Where(c => c.Status == LoanStatus.PendingGrant
            || c.Installments.Any(i => i.Status == InstallmentStatus.PendingPosting))]);

    public Task<IReadOnlyList<LoanContract>> GetOutstandingAsync(
        DateOnly asOf, int page, int pageSize, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<LoanContract>>([.. Contracts
            .Where(c => c.OutstandingAt(asOf) > 0m)
            .OrderBy(c => c.GrantDate)
            .ThenBy(c => c.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)]);

    public void Add(LoanContract contract) => Contracts.Add(contract);
}
