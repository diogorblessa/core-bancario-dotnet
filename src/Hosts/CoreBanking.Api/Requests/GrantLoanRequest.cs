using CoreBanking.Credit.Domain.Loans;

namespace CoreBanking.Api.Requests;

public sealed record GrantLoanRequest(
    Guid CustomerId,
    decimal Principal,
    IReadOnlyList<ScheduledInstallment>? Installments,
    DateOnly? GrantDate = null);
