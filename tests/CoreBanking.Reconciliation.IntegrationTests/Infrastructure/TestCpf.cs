using System.Globalization;

namespace CoreBanking.Reconciliation.IntegrationTests.Infrastructure;

// Copied from the ledger tests (test projects do not reference each other). Fictitious CPFs with valid check
// digits, so each test registers a new customer.
// They are random and belong to no one.
public static class TestCpf
{
    public static string Next()
    {
        var digits = Random.Shared.Next(100_000_000, 999_999_999).ToString(CultureInfo.InvariantCulture);
        digits += CheckDigit(digits);
        digits += CheckDigit(digits);

        return digits;
    }

    // Same weights as CpfNumber: (length + 1) down to 2.
    private static int CheckDigit(string digits)
    {
        var sum = 0;

        for (var i = 0; i < digits.Length; i++)
        {
            sum += (digits[i] - '0') * (digits.Length + 1 - i);
        }

        var remainder = sum % 11;

        return remainder < 2 ? 0 : 11 - remainder;
    }
}
