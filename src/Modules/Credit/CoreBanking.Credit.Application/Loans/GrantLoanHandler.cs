using CoreBanking.Credit.Application.Abstractions;
using CoreBanking.Credit.Domain;
using CoreBanking.Credit.Domain.Loans;
using CoreBanking.Ledger.Contracts.Customers;
using CoreBanking.Ledger.Contracts.Periods;
using CoreBanking.Ledger.Contracts.Postings;

using Microsoft.Extensions.Logging;

namespace CoreBanking.Credit.Application.Loans;

// Saves the contract as pending, posts to the ledger, then saves the outcome. The two modules share no transaction:
// if anything stops in between, the contract stays pending and ResendPendingPostingsHandler finishes it.
public sealed partial class GrantLoanHandler(
    ILoanContractRepository contracts,
    IUnitOfWork unitOfWork,
    ILoanLock locks,
    ICustomerLookup customers,
    IAccountingPeriodLookup periods,
    ILedgerPostingService ledger,
    TimeProvider time,
    ILogger<GrantLoanHandler> logger)
{
    public async Task<LoanView> HandleAsync(GrantLoanCommand command, CancellationToken ct)
    {
        // A copy of this request that is still running holds the key: wait for it, then return its contract.
        await using var requestLock = await locks.AcquireAsync(LoanPostings.RequestLock(command.IdempotencyKey), ct);

        if (await contracts.FindByRequestKeyAsync(command.IdempotencyKey, ct) is { } existing)
        {
            return existing switch
            {
                _ when existing.RequestHash != command.RequestHash => throw new CreditException(
                    "idempotency.key_reuse_mismatch", "Idempotency key was already used with a different request."),

                // The first answer may never have reached the client, so the refusal is repeated with the same code.
                { RejectionCode: { } code } => throw new LedgerRejectedException(
                    code, $"The ledger refused loan {existing.Id} with {code}."),
                _ => LoanView.From(existing),
            };
        }

        var customer = (await customers.GetAsync([command.CustomerId], ct)).SingleOrDefault()
            ?? throw new NotFoundException("Customer", command.CustomerId);

        var contract = LoanContract.Create(
            customer.Id,
            customer.AccountCode,
            command.Principal,
            command.GrantDate ?? CreditClock.Today(time),
            command.Installments,
            command.IdempotencyKey,
            command.RequestHash);

        // After the domain's own checks, so their errors come first, as when only the ledger checked the period.
        await LoanPostings.EnsurePeriodOpenAsync(periods, contract.GrantPostingDate, ct);

        // Taken before the contract is visible to the resender.
        await using var contractLock = await locks.AcquireAsync(LoanPostings.ContractLock(contract.Id), ct);
        contracts.Add(contract);
        await unitOfWork.SaveChangesAsync(ct);

        var key = LoanPostings.GrantKey(contract.Id, contract.GrantPostingDate);

        try
        {
            await ledger.PostAsync(LoanPostings.Grant(contract), key, ct);
        }
        catch (LedgerRejectedException ex)
        {
            contract.RejectGrant(ex.Code);
            await unitOfWork.SaveChangesAsync(ct);
            throw;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            // Unknown outcome: the ledger may have posted before failing. Only a resend with the same key can tell.
            LogLeftPending(logger, ex, key);

            return LoanView.From(contract);
        }

        contract.ConfirmGrant(contract.GrantPostingDate);
        await unitOfWork.SaveChangesAsync(ct);

        return LoanView.From(contract);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Ledger call failed, grant left pending (ledger key {LedgerKey})")]
    private static partial void LogLeftPending(ILogger logger, Exception exception, string ledgerKey);
}
