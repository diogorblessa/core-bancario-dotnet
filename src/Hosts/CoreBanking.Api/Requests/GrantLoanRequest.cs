using CoreBanking.Credit.Domain.Loans;

namespace CoreBanking.Api.Requests;

public sealed record GrantLoanRequest(
    Guid CustomerId,
    decimal Principal,
    DateOnly? GrantDate,
    IReadOnlyList<ScheduledInstallment>? Installments);
