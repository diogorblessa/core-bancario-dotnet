namespace CoreBanking.Ledger.Application.Queries;

public sealed record GetBalanceByCodeQuery(string Code, DateOnly? AsOf);
