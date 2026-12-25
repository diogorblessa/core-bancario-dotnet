namespace CoreBanking.Ledger.Application.Queries;

public sealed record ListCustomersQuery(string? Search, int Page, int PageSize);
