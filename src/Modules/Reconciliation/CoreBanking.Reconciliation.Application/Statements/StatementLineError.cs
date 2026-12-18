namespace CoreBanking.Reconciliation.Application.Statements;

public sealed record StatementLineError(int LineNumber, string Code);
