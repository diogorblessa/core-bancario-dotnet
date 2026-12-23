using CoreBanking.Ledger.Application.Abstractions;
using CoreBanking.Ledger.Domain.Accounts;

namespace CoreBanking.Ledger.Application.Queries;

// The balance of an internal account found by its code. Customer codes answer 404 like a missing one,
// for the same reason as in GetAccountDayEntriesHandler: they are sequential and easy to guess.
public sealed class GetBalanceByCodeHandler(IAccountRepository accounts, GetBalanceHandler balances)
{
    public async Task<BalanceView> HandleAsync(GetBalanceByCodeQuery query, CancellationToken ct)
    {
        var account = await accounts.FindByCodeAsync(query.Code, ct);
        if (account is null || account.Type == AccountType.CustomerDeposit)
        {
            throw new NotFoundException("Account", query.Code);
        }

        return await balances.HandleAsync(new GetBalanceQuery(account.Id, query.AsOf), ct);
    }
}
