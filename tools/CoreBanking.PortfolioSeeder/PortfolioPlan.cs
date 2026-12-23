using System.Globalization;

namespace CoreBanking.PortfolioSeeder;

// What the seeder sends to the API, built from a seed and today's month only: the same seed in the same month gives
// the same plan, so a rerun sends the same requests with the same keys and the API replays them.
public sealed record PortfolioPlan(
    IReadOnlyList<PlannedCustomer> Customers,
    IReadOnlyList<PlannedDeposit> Deposits,
    IReadOnlyList<PlannedLoan> Loans,
    IReadOnlyList<PlannedPayment> Payments,
    IReadOnlyList<string> PeriodsToClose)
{
    // The ledger's first period (ADR 0009): nothing is booked before it.
    public static readonly DateOnly LedgerStart = new(2026, 1, 1);

    private const int CustomerCount = 30;
    private const int LoanCount = 50;

    private static readonly string[] FirstNames =
    [
        "Ana", "Bruno", "Carla", "Daniel", "Eduarda", "Felipe", "Gabriela", "Henrique", "Isabela", "João",
        "Larissa", "Marcos", "Natália", "Otávio", "Patrícia", "Rafael", "Sofia", "Thiago", "Vanessa", "Wagner",
    ];

    private static readonly string[] LastNames =
    [
        "Almeida", "Barbosa", "Cardoso", "Costa", "Ferreira", "Gomes", "Lima", "Martins", "Oliveira", "Pereira",
        "Ribeiro", "Rocha", "Santos", "Silva", "Souza",
    ];

    public static PortfolioPlan Build(int seed, DateOnly today)
    {
        var lastCompleteStart = new DateOnly(today.Year, today.Month, 1).AddMonths(-1);
        var lastCompleteEnd = lastCompleteStart.AddMonths(1).AddDays(-1);

        if (lastCompleteStart < LedgerStart)
        {
            throw new ArgumentOutOfRangeException(
                nameof(today), today, $"There is no complete month since {LedgerStart:yyyy-MM} to fill yet.");
        }

        var random = new Random(seed);
        var customers = BuildCustomers(random);
        var loans = BuildLoans(random, lastCompleteEnd);
        var payments = BuildPayments(random, loans, lastCompleteEnd);
        var deposits = BuildDeposits(random, customers, loans, payments);

        // The last complete month stays open, for a reversal there before it is closed.
        var periods = new List<string>();
        for (var period = LedgerStart; period < lastCompleteStart; period = period.AddMonths(1))
        {
            periods.Add(period.ToString("yyyy-MM", CultureInfo.InvariantCulture));
        }

        return new PortfolioPlan(customers, deposits, loans, payments, periods);
    }

    private static List<PlannedCustomer> BuildCustomers(Random random)
    {
        var documents = new HashSet<string>(StringComparer.Ordinal);
        var customers = new List<PlannedCustomer>();

        for (var number = 1; number <= CustomerCount; number++)
        {
            var name = $"{FirstNames[random.Next(FirstNames.Length)]} {LastNames[random.Next(LastNames.Length)]}";

            string document;
            do
            {
                document = NewCpf(random);
            }
            while (!documents.Add(document));

            customers.Add(new PlannedCustomer(number, name, document));
        }

        return customers;
    }

    private static List<PlannedLoan> BuildLoans(Random random, DateOnly lastCompleteEnd)
    {
        var grantDays = lastCompleteEnd.DayNumber - LedgerStart.DayNumber + 1;
        var loans = new List<PlannedLoan>();

        for (var number = 1; number <= LoanCount; number++)
        {
            var customer = random.Next(1, CustomerCount + 1);
            var grantDate = LedgerStart.AddDays(random.Next(grantDays));
            var count = random.Next(3, 13);

            // Whole reais from 1,000 to 50,000, split in cents: the last installment takes what the division left.
            var principalCents = random.Next(1_000, 50_001) * 100L;
            var installmentCents = principalCents / count;
            var installments = Enumerable.Range(1, count)
                .Select(k => new PlannedInstallment(
                    grantDate.AddMonths(k),
                    (k < count ? installmentCents : principalCents - installmentCents * (count - 1)) / 100m))
                .ToList();

            loans.Add(new PlannedLoan(number, customer, principalCents / 100m, grantDate, installments));
        }

        return loans;
    }

    // Every installment due by the end of the last complete month is paid on its due date, except in about 10% of
    // the loans, which stop paying at some installment and are left with overdue ones.
    private static List<PlannedPayment> BuildPayments(Random random, List<PlannedLoan> loans, DateOnly lastCompleteEnd)
    {
        int DueCount(PlannedLoan loan) => loan.Installments.Count(i => i.DueDate <= lastCompleteEnd);

        var withDueInstallments = loans.Where(l => DueCount(l) > 0).ToList();
        var late = withDueInstallments
            .OrderBy(_ => random.Next())
            .Take(Math.Max(1, withDueInstallments.Count / 10))
            .Select(l => l.Number)
            .ToHashSet();

        var payments = new List<PlannedPayment>();

        foreach (var loan in withDueInstallments)
        {
            var paid = late.Contains(loan.Number) ? random.Next(DueCount(loan)) : DueCount(loan);

            payments.AddRange(loan.Installments
                .Take(paid)
                .Select((installment, index) =>
                    new PlannedPayment(loan.Number, index + 1, installment.Amount, installment.DueDate)));
        }

        // In date order, as they would have happened.
        return [.. payments.OrderBy(p => p.PaymentDate).ThenBy(p => p.LoanNumber).ThenBy(p => p.InstallmentNumber)];
    }

    // One deposit per customer on the ledger's first day: what the customer will pay plus a cushion, so no payment
    // depends on the loan's own money still being in the account.
    private static List<PlannedDeposit> BuildDeposits(
        Random random, List<PlannedCustomer> customers, List<PlannedLoan> loans, List<PlannedPayment> payments) =>
        [.. customers.Select(customer =>
        {
            var loanNumbers = loans.Where(l => l.CustomerNumber == customer.Number).Select(l => l.Number).ToHashSet();
            var toPay = payments.Where(p => loanNumbers.Contains(p.LoanNumber)).Sum(p => p.Amount);
            var cushion = random.Next(500, 5_001);

            return new PlannedDeposit(customer.Number, customer.Number, toPay + cushion, LedgerStart);
        })];

    // Nine random digits and the two check digits. A CPF with every digit equal is invalid, so it is drawn again.
    private static string NewCpf(Random random)
    {
        while (true)
        {
            var digits = new int[11];
            for (var i = 0; i < 9; i++)
            {
                digits[i] = random.Next(10);
            }

            if (digits.Take(9).Distinct().Count() == 1)
            {
                continue;
            }

            digits[9] = CheckDigit(digits, 9);
            digits[10] = CheckDigit(digits, 10);

            return string.Concat(digits);
        }
    }

    // Weights go from (length + 1) down to 2, as in the ledger's CpfNumber.
    private static int CheckDigit(int[] digits, int length)
    {
        var sum = 0;
        for (var i = 0; i < length; i++)
        {
            sum += digits[i] * (length + 1 - i);
        }

        var remainder = sum % 11;

        return remainder < 2 ? 0 : 11 - remainder;
    }
}

public sealed record PlannedCustomer(int Number, string Name, string Document);

public sealed record PlannedDeposit(int Number, int CustomerNumber, decimal Amount, DateOnly BookingDate);

public sealed record PlannedInstallment(DateOnly DueDate, decimal Amount);

public sealed record PlannedLoan(
    int Number, int CustomerNumber, decimal Principal, DateOnly GrantDate, IReadOnlyList<PlannedInstallment> Installments);

public sealed record PlannedPayment(int LoanNumber, int InstallmentNumber, decimal Amount, DateOnly PaymentDate);
