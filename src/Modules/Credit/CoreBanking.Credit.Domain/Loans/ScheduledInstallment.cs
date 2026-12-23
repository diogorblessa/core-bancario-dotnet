namespace CoreBanking.Credit.Domain.Loans;

public sealed record ScheduledInstallment(DateOnly DueDate, decimal Amount);
