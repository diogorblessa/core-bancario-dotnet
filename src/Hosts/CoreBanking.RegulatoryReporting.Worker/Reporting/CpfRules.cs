namespace CoreBanking.RegulatoryReporting.Worker.Reporting;

// Same rule as the ledger's CpfNumber, copied because the worker references no module. Stricter on input: the API
// returns the CPF normalized, so a mask here means bad data, not a format to accept.
public static class CpfRules
{
    public static bool IsValid(string document) =>
        document.Length == 11
        && document.All(char.IsAsciiDigit)
        && document.Any(c => c != document[0])
        && ToNumber(document[9]) == CheckDigit(document[..9])
        && ToNumber(document[10]) == CheckDigit(document[..10]);

    // Weights go from (length + 1) down to 2: 10..2 for the first digit, 11..2 for the second.
    private static int CheckDigit(string digits)
    {
        var sum = 0;

        for (var i = 0; i < digits.Length; i++)
        {
            sum += ToNumber(digits[i]) * (digits.Length + 1 - i);
        }

        var remainder = sum % 11;

        return remainder < 2 ? 0 : 11 - remainder;
    }

    private static int ToNumber(char digit) => digit - '0';
}
