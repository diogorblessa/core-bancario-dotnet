namespace CoreBanking.Credit.Domain.Loans;

// Changes only through LoanContract, which knows the rules that involve the other installments.
public sealed class Installment
{
    public int Number { get; private set; }

    public DateOnly DueDate { get; private set; }

    public decimal Amount { get; private set; }

    public InstallmentStatus Status { get; private set; }

    // Date sent to the ledger. PaidOn is the date the ledger confirmed.
    public DateOnly? PaymentPostingDate { get; private set; }

    public DateOnly? PaidOn { get; private set; }

    // Used by EF Core to materialize installments from the database.
    private Installment()
    {
    }

    internal Installment(int number, DateOnly dueDate, decimal amount)
    {
        Number = number;
        DueDate = dueDate;
        Amount = amount;
        Status = InstallmentStatus.Open;
    }

    internal void StartPayment(DateOnly paymentDate)
    {
        Status = InstallmentStatus.PendingPosting;
        PaymentPostingDate = paymentDate;
    }

    internal void ConfirmPayment(DateOnly bookingDate)
    {
        Status = InstallmentStatus.Paid;
        PaidOn = bookingDate;
    }

    internal void CancelPayment()
    {
        Status = InstallmentStatus.Open;
        PaymentPostingDate = null;
    }

    internal void RedatePayment(DateOnly newDate) => PaymentPostingDate = newDate;

    internal bool IsUnpaidAt(DateOnly asOf) => PaidOn is null || PaidOn > asOf;
}
