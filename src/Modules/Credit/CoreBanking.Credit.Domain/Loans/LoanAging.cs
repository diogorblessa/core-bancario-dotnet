namespace CoreBanking.Credit.Domain.Loans;

public sealed record LoanAging(decimal DueUpTo90Days, decimal DueOver90Days, decimal Overdue)
{
    public decimal Total => DueUpTo90Days + DueOver90Days + Overdue;
}
