using CoreBanking.Credit.Application.Abstractions;
using CoreBanking.Credit.Domain;
using CoreBanking.Credit.Domain.Loans;
using CoreBanking.Ledger.Contracts.Periods;
using CoreBanking.Ledger.Contracts.Postings;

using Microsoft.Extensions.Logging;

namespace CoreBanking.Credit.Application.Loans;

// Same steps as GrantLoanHandler: pending, ledger, outcome.
public sealed partial class PayInstallmentHandler(
    ILoanContractRepository contracts,
    IUnitOfWork unitOfWork,
    ILoanLock locks,
    IAccountingPeriodLookup periods,
    ILedgerPostingService ledger,
    TimeProvider time,
    ILogger<PayInstallmentHandler> logger)
{
    public async Task<LoanView> HandleAsync(PayInstallmentCommand command, CancellationToken ct)
    {
        await using var contractLock = await locks.AcquireAsync(LoanPostings.ContractLock(command.ContractId), ct);
        var contract = await contracts.GetAsync(command.ContractId, ct)
            ?? throw new NotFoundException("Loan", command.ContractId);

        // A repeat of a payment already made or waiting for the ledger: nothing to post. The date is not compared,
        // because a redated payment no longer has the one requested.
        if (contract.Installments.FirstOrDefault(i => i.Number == command.Number) is
            { Status: not InstallmentStatus.Open } started && started.Amount == command.Amount)
        {
            return LoanView.From(contract);
        }

        var paymentDate = command.PaymentDate ?? CreditClock.Today(time);
        var installment = contract.StartPayment(command.Number, command.Amount, paymentDate);

        // After the domain's own checks, so their errors come first. Nothing is saved: the payment is undone in memory.
        try
        {
            await LoanPostings.EnsurePeriodOpenAsync(periods, paymentDate, ct);
        }
        catch (LedgerRejectedException)
        {
            contract.CancelPayment(installment.Number);
            throw;
        }

        await unitOfWork.SaveChangesAsync(ct);

        var key = LoanPostings.PaymentKey(contract.Id, installment.Number, paymentDate);

        try
        {
            await ledger.PostAsync(LoanPostings.Payment(contract, installment), key, ct);
        }
        catch (LedgerRejectedException)
        {
            contract.CancelPayment(installment.Number);
            await unitOfWork.SaveChangesAsync(ct);
            throw;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            LogLeftPending(logger, ex, key);

            return LoanView.From(contract);
        }

        contract.ConfirmPayment(installment.Number, paymentDate);
        await unitOfWork.SaveChangesAsync(ct);

        return LoanView.From(contract);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Ledger call failed, payment left pending (ledger key {LedgerKey})")]
    private static partial void LogLeftPending(ILogger logger, Exception exception, string ledgerKey);
}
