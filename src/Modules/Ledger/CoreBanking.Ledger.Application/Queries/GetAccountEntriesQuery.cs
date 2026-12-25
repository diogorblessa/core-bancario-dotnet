namespace CoreBanking.Ledger.Application.Queries;

public sealed record GetAccountEntriesQuery(Guid AccountId, DateOnly? AsOf = null, int Page = 1, int PageSize = 50);
