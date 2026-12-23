namespace CoreBanking.Credit.Application.Loans;

// Without PaymentDate, the installment is paid today.
public sealed record PayInstallmentCommand(Guid ContractId, int Number, decimal Amount, DateOnly? PaymentDate);
