using CoreBanking.Ledger.Application.Abstractions;

namespace CoreBanking.Ledger.Application.Queries;

public sealed class GetAccountEntriesHandler(IAccountRepository accounts, IJournalEntryRepository entries)
{
    public async Task<AccountStatementView> HandleAsync(GetAccountEntriesQuery query, CancellationToken ct)
    {
        Paging.EnsureValid(query.Page, query.PageSize);

        if (await accounts.GetByIdAsync(query.AccountId, ct) is null)
        {
            throw new NotFoundException("Account", query.AccountId);
        }

        var (totalItems, items) = await entries.GetStatementAsync(
            query.AccountId, query.AsOf, query.Page, query.PageSize, ct);

        return new AccountStatementView(totalItems, items);
    }
}
