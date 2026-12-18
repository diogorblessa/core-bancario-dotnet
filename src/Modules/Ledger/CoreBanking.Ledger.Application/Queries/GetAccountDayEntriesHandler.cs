using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Domain.Accounts;

namespace CoreBanking.Ledger.Application.Queries;

// The postings of one account on one booking date, found by the account code.
// The statement generator reads the settlement account (1.1.2) through it.
// Only internal accounts: customer codes are sequential and easy to guess, so they answer 404 like a missing code.
public sealed class GetAccountDayEntriesHandler(IAccountRepository accounts, IJournalEntryRepository entries)
{
    public async Task<IReadOnlyList<AccountDayEntry>> HandleAsync(GetAccountDayEntriesQuery query, CancellationToken ct)
    {
        Paging.EnsureValid(query.Page, query.PageSize);

        var account = await accounts.FindByCodeAsync(query.Code, ct);
        if (account is null || account.Type == AccountType.CustomerDeposit)
        {
            throw new NotFoundException("Account", query.Code);
        }

        return await entries.GetDayEntriesAsync(account.Id, query.Date, query.Page, query.PageSize, ct);
    }
}
