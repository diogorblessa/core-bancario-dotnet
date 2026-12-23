namespace CoreBanking.Credit.Domain;

public sealed class CreditException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
