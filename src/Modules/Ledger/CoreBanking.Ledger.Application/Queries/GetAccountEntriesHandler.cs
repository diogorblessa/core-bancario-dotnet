using CoreBanking.Ledger.Application.Abstractions;

namespace CoreBanking.Ledger.Application.Queries;

public sealed class GetAccountEntriesHandler(IAccountRepository accounts, IJournalEntryRepository entries)
{
    public async Task<IReadOnlyList<AccountStatementLine>> HandleAsync(GetAccountEntriesQuery query, CancellationToken ct)
    {
        Paging.EnsureValid(query.Page, query.PageSize);

        if (await accounts.GetByIdAsync(query.AccountId, ct) is null)
        {
            throw new NotFoundException("Account", query.AccountId);
        }

        return await entries.GetStatementAsync(query.AccountId, query.Page, query.PageSize, ct);
    }
}
