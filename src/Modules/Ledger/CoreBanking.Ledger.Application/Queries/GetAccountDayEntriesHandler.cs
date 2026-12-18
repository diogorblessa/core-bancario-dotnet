using CoreBanking.Ledger.Application.Abstractions;

namespace CoreBanking.Ledger.Application.Queries;

// The postings of one account on one booking date, found by the account code.
// The statement generator reads the settlement account (1.1.2) through it.
public sealed class GetAccountDayEntriesHandler(IAccountRepository accounts, IJournalEntryRepository entries)
{
    public async Task<IReadOnlyList<AccountDayEntry>> HandleAsync(GetAccountDayEntriesQuery query, CancellationToken ct)
    {
        Paging.EnsureValid(query.Page, query.PageSize);

        var account = await accounts.FindByCodeAsync(query.Code, ct)
            ?? throw new NotFoundException("Account", query.Code);

        return await entries.GetDayEntriesAsync(account.Id, query.Date, query.Page, query.PageSize, ct);
    }
}
