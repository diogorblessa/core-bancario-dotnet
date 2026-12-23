namespace CoreBanking.Credit.Application.Loans;

public sealed record GetLoansQuery(DateOnly AsOf, int Page = 1, int PageSize = 50);
