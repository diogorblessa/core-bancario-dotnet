namespace CoreBanking.Ledger.Application.Queries;

public sealed record GetAccountDayEntriesQuery(string Code, DateOnly Date, int Page = 1, int PageSize = 50);
