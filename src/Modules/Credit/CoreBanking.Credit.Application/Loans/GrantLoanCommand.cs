using CoreBanking.Credit.Domain.Loans;

namespace CoreBanking.Credit.Application.Loans;

// Without GrantDate, the loan is granted today.
public sealed record GrantLoanCommand(
    string IdempotencyKey,
    string RequestHash,
    Guid CustomerId,
    decimal Principal,
    DateOnly? GrantDate,
    IReadOnlyList<ScheduledInstallment> Installments);
