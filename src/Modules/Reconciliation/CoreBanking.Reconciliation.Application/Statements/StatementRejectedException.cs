namespace CoreBanking.Reconciliation.Application.Statements;

// The whole file is rejected. Errors lists the first invalid lines (up to StatementCsvParser.MaxReportedErrors)
// and InvalidLineCount counts all of them. Both are empty when the file is rejected as a whole (wrong header, too
// many lines).
public sealed class StatementRejectedException(
    string code, string message, IReadOnlyList<StatementLineError> errors, int invalidLineCount = 0)
    : Exception(message)
{
    public string Code { get; } = code;

    public IReadOnlyList<StatementLineError> Errors { get; } = errors;

    public int InvalidLineCount { get; } = invalidLineCount;
}
