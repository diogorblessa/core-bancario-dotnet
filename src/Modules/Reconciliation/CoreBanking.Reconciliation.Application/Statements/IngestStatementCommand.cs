namespace CoreBanking.Reconciliation.Application.Statements;

public sealed record IngestStatementCommand(DateOnly Date, TextReader Csv);
