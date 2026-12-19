namespace CoreBanking.Reconciliation.Application.Statements;

// The whole file is rejected. Errors lists the first invalid lines (up to StatementCsvParser.MaxReportedErrors)
// and InvalidLineCount counts all of them. Both are empty when the header is wrong.
public sealed class StatementRejectedException(string code, IReadOnlyList<StatementLineError> errors, int invalidLineCount = 0)
    : Exception(errors.Count == 0
        ? $"The first line must be the header '{StatementCsvParser.Header}'."
        : $"The statement has {invalidLineCount} invalid line(s).")
{
    public string Code { get; } = code;

    public IReadOnlyList<StatementLineError> Errors { get; } = errors;

    public int InvalidLineCount { get; } = invalidLineCount;
}
