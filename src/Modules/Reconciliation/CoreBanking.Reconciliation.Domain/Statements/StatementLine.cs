namespace CoreBanking.Reconciliation.Domain.Statements;

public sealed record StatementLine(int LineNumber, string ExternalReference, DateOnly Date, decimal Amount);
