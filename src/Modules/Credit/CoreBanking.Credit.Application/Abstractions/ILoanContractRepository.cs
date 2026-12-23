using CoreBanking.Credit.Domain.Loans;

namespace CoreBanking.Credit.Application.Abstractions;

public interface ILoanContractRepository
{
    Task<LoanContract?> GetAsync(Guid id, CancellationToken ct);

    // The key is compared exactly: "Key-A" does not find "key-a".
    Task<LoanContract?> FindByRequestKeyAsync(string key, CancellationToken ct);

    // Contracts whose grant or some payment is waiting for the ledger. Read only, like GetOutstandingAsync.
    Task<IReadOnlyList<LoanContract>> GetWithPendingPostingsAsync(CancellationToken ct);

    // Contracts granted up to asOf that still had something to pay on that date, by grant date. Read only: changes to
    // them are not saved.
    Task<IReadOnlyList<LoanContract>> GetOutstandingAsync(DateOnly asOf, int page, int pageSize, CancellationToken ct);

    void Add(LoanContract contract);
}
