namespace CoreBanking.Reconciliation.Application.Statements;

// The whole file is rejected. Errors lists every invalid line; it is empty when the header is wrong.
public sealed class StatementRejectedException(string code, IReadOnlyList<StatementLineError> errors)
    : Exception(errors.Count == 0
        ? $"The first line must be the header '{StatementCsvParser.Header}'."
        : $"The statement has {errors.Count} invalid line(s).")
{
    public string Code { get; } = code;

    public IReadOnlyList<StatementLineError> Errors { get; } = errors;
}
