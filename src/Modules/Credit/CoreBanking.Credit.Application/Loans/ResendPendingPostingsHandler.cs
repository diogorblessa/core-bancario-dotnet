using CoreBanking.Credit.Application.Abstractions;
using CoreBanking.Credit.Domain;
using CoreBanking.Credit.Domain.Loans;
using CoreBanking.Ledger.Contracts.Postings;

using Microsoft.Extensions.Logging;

namespace CoreBanking.Credit.Application.Loans;

// Finishes what GrantLoanHandler and PayInstallmentHandler left pending, with the same key. If the ledger had already
// posted, it replays and nothing is posted twice.
public sealed partial class ResendPendingPostingsHandler(
    ILoanContractRepository contracts,
    IUnitOfWork unitOfWork,
    ILoanLock locks,
    ILedgerPostingService ledger,
    TimeProvider time,
    ILogger<ResendPendingPostingsHandler> logger)
{
    // Returns how many postings the ledger confirmed.
    public async Task<int> HandleAsync(CancellationToken ct)
    {
        var posted = 0;

        foreach (var contractId in (await contracts.GetWithPendingPostingsAsync(ct)).Select(c => c.Id).ToList())
        {
            IAsyncDisposable contractLock;

            try
            {
                contractLock = await locks.AcquireAsync(LoanPostings.ContractLock(contractId), ct);
            }
            catch (ConcurrencyConflictException)
            {
                // A request has held this contract for longer than the lock waits. It stays pending for the next cycle,
                // and the other contracts are not held up by it.
                LogBusy(logger, contractId);

                continue;
            }

            await using var heldLock = contractLock;

            // Read again under the lock: the request that was running may have finished it.
            var contract = await contracts.GetAsync(contractId, ct);
            var pendingPayment = contract?.Installments.FirstOrDefault(i => i.Status == InstallmentStatus.PendingPosting);

            var confirmed = contract switch
            {
                { Status: LoanStatus.PendingGrant } => await ResendAsync(
                    () => LoanPostings.GrantKey(contract.Id, contract.GrantPostingDate),
                    () => LoanPostings.Grant(contract),
                    confirm: () => contract.ConfirmGrant(contract.GrantPostingDate),
                    cancel: contract.RejectGrant,
                    redate: contract.RedateGrant,
                    ct),
                not null when pendingPayment is { Number: var number } => await ResendAsync(
                    () => LoanPostings.PaymentKey(contract.Id, number, LoanPostings.PostingDate(pendingPayment)),
                    () => LoanPostings.Payment(contract, pendingPayment),
                    confirm: () => contract.ConfirmPayment(number, LoanPostings.PostingDate(pendingPayment)),
                    cancel: _ => contract.CancelPayment(number),
                    redate: date => contract.RedatePayment(number, date),
                    ct),
                _ => false,
            };

            posted += confirmed ? 1 : 0;
        }

        return posted;
    }

    // key and request are functions because redating changes both. cancel receives the ledger's error code.
    private async Task<bool> ResendAsync(
        Func<string> key,
        Func<LedgerPostingRequest> request,
        Action confirm,
        Action<string> cancel,
        Action<DateOnly> redate,
        CancellationToken ct)
    {
        try
        {
            try
            {
                await ledger.PostAsync(request(), key(), ct);
            }
            catch (LedgerRejectedException ex) when (ex.Code == LoanPostings.ClosedPeriod)
            {
                // The period closed while this was pending. The old key was never posted (the ledger would have
                // replayed it) and can no longer be. Saved before the call, so a lost response is resent with this date.
                var today = CreditClock.Today(time);
                LogRedated(logger, key(), today);
                redate(today);
                await unitOfWork.SaveChangesAsync(ct);
                await ledger.PostAsync(request(), key(), ct);
            }
        }
        catch (LedgerRejectedException ex)
        {
            LogRejected(logger, key(), ex.Code);
            cancel(ex.Code);
            await unitOfWork.SaveChangesAsync(ct);

            return false;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            LogStillPending(logger, ex, key());

            return false;
        }

        confirm();
        await unitOfWork.SaveChangesAsync(ct);
        LogPosted(logger, key());

        return true;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Loan {ContractId} is locked by another operation, left for the next cycle")]
    private static partial void LogBusy(ILogger logger, Guid contractId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Pending posting confirmed by the ledger (ledger key {LedgerKey})")]
    private static partial void LogPosted(ILogger logger, string ledgerKey);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Period closed while the posting was pending, redated to {NewDate} (ledger key {LedgerKey})")]
    private static partial void LogRedated(ILogger logger, string ledgerKey, DateOnly newDate);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Pending posting refused by the ledger with {Code} and undone (ledger key {LedgerKey})")]
    private static partial void LogRejected(ILogger logger, string ledgerKey, string code);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Ledger call failed, posting still pending (ledger key {LedgerKey})")]
    private static partial void LogStillPending(ILogger logger, Exception exception, string ledgerKey);
}
