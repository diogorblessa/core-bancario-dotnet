namespace CoreBanking.Api.Requests;

public sealed record PayInstallmentRequest(int Number, decimal Amount, DateOnly? PaymentDate = null);
