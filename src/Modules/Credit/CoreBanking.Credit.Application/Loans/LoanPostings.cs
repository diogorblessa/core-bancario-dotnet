using CoreBanking.Credit.Domain.Loans;
using CoreBanking.Ledger.Contracts.Accounts;
using CoreBanking.Ledger.Contracts.Periods;
using CoreBanking.Ledger.Contracts.Postings;

namespace CoreBanking.Credit.Application.Loans;

// What each operation posts to the ledger. Everything comes from the saved contract, so a resend builds the same key
// and the same request: the ledger replays it if it was already posted.
public static class LoanPostings
{
    internal const string ClosedPeriod = "entry.booking_date_in_closed_period";

    // "O" is yyyy-MM-dd in any culture. The date is part of the key: a redated posting is a new operation for the ledger.
    public static string GrantKey(Guid contractId, DateOnly date) => $"loan-grant:{contractId}:{date:O}";

    public static string PaymentKey(Guid contractId, int number, DateOnly date) =>
        $"loan-payment:{contractId}:{number}:{date:O}";

    // The bank gains the right to receive the principal, and the money enters the customer's account.
    public static LedgerPostingRequest Grant(LoanContract contract) => new(
        contract.GrantPostingDate,
        "Loan grant",
        $"loan-{contract.Id}",
        [
            new LedgerPostingLine(LedgerAccountCodes.LoansReceivable, LedgerPostingSide.Debit, contract.Principal),
            new LedgerPostingLine(contract.CustomerAccountCode, LedgerPostingSide.Credit, contract.Principal),
        ]);

    // The opposite: the money leaves the customer's account and the amount to receive goes down.
    public static LedgerPostingRequest Payment(LoanContract contract, Installment installment) => new(
        PostingDate(installment),
        $"Loan installment {installment.Number} payment",
        $"loan-{contract.Id}-{installment.Number}",
        [
            new LedgerPostingLine(contract.CustomerAccountCode, LedgerPostingSide.Debit, installment.Amount),
            new LedgerPostingLine(LedgerAccountCodes.LoansReceivable, LedgerPostingSide.Credit, installment.Amount),
        ]);

    // The ledger would refuse this date with the same code. Refused before anything is saved: once pending, a technical
    // failure on the first call would leave the operation to the resender, which redates whatever finds its period
    // closed, including a date that was closed from the start.
    internal static async Task EnsurePeriodOpenAsync(IAccountingPeriodLookup periods, DateOnly date, CancellationToken ct)
    {
        if (await periods.IsClosedAsync(date, ct))
        {
            throw new LedgerRejectedException(ClosedPeriod, $"The period of {date:O} is closed.");
        }
    }

    internal static DateOnly PostingDate(Installment installment) => installment.PaymentPostingDate
        ?? throw new InvalidOperationException($"Installment {installment.Number} has no payment waiting for the ledger.");

    // Names for ILoanLock.
    internal static string RequestLock(string requestKey) => $"loan-request:{requestKey}";

    internal static string ContractLock(Guid contractId) => $"loan:{contractId}";
}
