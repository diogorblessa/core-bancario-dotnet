namespace CoreBanking.Reconciliation.Domain;

public sealed class ReconciliationException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
