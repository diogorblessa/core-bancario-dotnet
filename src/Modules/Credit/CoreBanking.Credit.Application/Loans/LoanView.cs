using CoreBanking.Credit.Domain.Loans;

namespace CoreBanking.Credit.Application.Loans;

public sealed record LoanView(
    Guid Id,
    Guid CustomerId,
    decimal Principal,
    DateOnly? GrantDate,
    LoanStatus Status,
    IReadOnlyList<InstallmentView> Installments)
{
    public static LoanView From(LoanContract contract) => new(
        contract.Id,
        contract.CustomerId,
        contract.Principal,
        contract.GrantDate,
        contract.Status,
        [.. contract.Installments
            .OrderBy(i => i.Number)
            .Select(i => new InstallmentView(i.Number, i.DueDate, i.Amount, i.Status, i.PaidOn))]);
}

public sealed record InstallmentView(
    int Number, DateOnly DueDate, decimal Amount, InstallmentStatus Status, DateOnly? PaidOn);
