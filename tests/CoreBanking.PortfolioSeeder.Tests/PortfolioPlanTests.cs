using System.Text.Json;

namespace CoreBanking.PortfolioSeeder.Tests;

public class PortfolioPlanTests
{
    // Last complete month: 2026-11. Penultimate: 2026-10.
    private static readonly DateOnly Today = new(2026, 12, 19);
    private static readonly DateOnly LastCompleteMonthEnd = new(2026, 11, 30);

    private static readonly PortfolioPlan Plan = PortfolioPlan.Build(seed: 2026, Today);

    [Fact]
    public void Build_IsDeterministic()
    {
        var again = PortfolioPlan.Build(seed: 2026, Today);
        var other = PortfolioPlan.Build(seed: 7, Today);

        Assert.Equal(JsonSerializer.Serialize(Plan), JsonSerializer.Serialize(again));
        Assert.NotEqual(JsonSerializer.Serialize(Plan), JsonSerializer.Serialize(other));
    }

    // Another day of the same month gives the same plan: a rerun in the same month only replays.
    [Fact]
    public void Build_SameMonth_SamePlan()
    {
        var laterInMonth = PortfolioPlan.Build(seed: 2026, new DateOnly(2026, 12, 31));

        Assert.Equal(JsonSerializer.Serialize(Plan), JsonSerializer.Serialize(laterInMonth));
    }

    [Fact]
    public void Build_CreatesCustomersWithValidUniqueCpfs()
    {
        Assert.Equal(30, Plan.Customers.Count);
        Assert.All(Plan.Customers, c => Assert.True(IsValidCpf(c.Document), c.Document));
        Assert.Equal(30, Plan.Customers.Select(c => c.Document).Distinct().Count());
    }

    [Fact]
    public void Build_EveryLoanScheduleSumsToPrincipal()
    {
        Assert.Equal(50, Plan.Loans.Count);
        Assert.All(Plan.Loans, loan =>
        {
            Assert.Equal(loan.Principal, loan.Installments.Sum(i => i.Amount));
            Assert.InRange(loan.Installments.Count, 3, 12);
            Assert.InRange(loan.GrantDate, PortfolioPlan.LedgerStart, LastCompleteMonthEnd);
            Assert.Contains(loan.CustomerNumber, Plan.Customers.Select(c => c.Number));

            // Due dates come after the grant and go up, as the credit domain requires.
            var previous = loan.GrantDate;
            foreach (var installment in loan.Installments)
            {
                Assert.True(installment.DueDate > previous);
                Assert.True(installment.Amount > 0m);
                Assert.Equal(installment.Amount, decimal.Round(installment.Amount, 2));
                previous = installment.DueDate;
            }
        });
    }

    [Fact]
    public void Build_PaymentsNeverAfterToday_AndSomeOverdueLeftOpen()
    {
        Assert.NotEmpty(Plan.Payments);
        Assert.All(Plan.Payments, payment =>
        {
            var installment = Plan.Loans.Single(l => l.Number == payment.LoanNumber)
                .Installments[payment.InstallmentNumber - 1];

            Assert.True(payment.PaymentDate <= LastCompleteMonthEnd);
            Assert.Equal(installment.Amount, payment.Amount);
            Assert.Equal(installment.DueDate, payment.PaymentDate);
        });

        // Installments are paid in order: a loan's payments are 1, 2, ..., k.
        foreach (var byLoan in Plan.Payments.GroupBy(p => p.LoanNumber))
        {
            Assert.Equal(Enumerable.Range(1, byLoan.Count()), byLoan.Select(p => p.InstallmentNumber).Order());
        }

        var overdueLoans = Plan.Loans.Count(loan =>
            loan.Installments.Count(i => i.DueDate <= LastCompleteMonthEnd)
            > Plan.Payments.Count(p => p.LoanNumber == loan.Number));
        Assert.InRange(overdueLoans, 1, Plan.Loans.Count / 5);
    }

    [Fact]
    public void Build_ClosesUpToPenultimateCompleteMonth()
    {
        Assert.Equal(
            ["2026-01", "2026-02", "2026-03", "2026-04", "2026-05", "2026-06", "2026-07", "2026-08", "2026-09", "2026-10"],
            Plan.PeriodsToClose);
    }

    [Fact]
    public void Build_DepositsCoverPayments()
    {
        Assert.All(Plan.Customers, customer =>
        {
            var loans = Plan.Loans.Where(l => l.CustomerNumber == customer.Number).Select(l => l.Number).ToHashSet();
            var paid = Plan.Payments.Where(p => loans.Contains(p.LoanNumber)).Sum(p => p.Amount);
            var deposits = Plan.Deposits.Where(d => d.CustomerNumber == customer.Number).ToList();

            Assert.NotEmpty(deposits);
            Assert.True(deposits.Sum(d => d.Amount) >= paid, $"Customer {customer.Number}");
            Assert.All(deposits, d => Assert.Equal(PortfolioPlan.LedgerStart, d.BookingDate));
        });
    }

    [Fact]
    public void Build_NoCompleteMonthSinceLedgerStart_Throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => PortfolioPlan.Build(seed: 2026, new DateOnly(2026, 1, 15)));

    // Written apart from the seeder's generator, so a wrong check digit there fails here.
    private static bool IsValidCpf(string cpf)
    {
        if (cpf.Length != 11 || !cpf.All(char.IsAsciiDigit) || cpf.Distinct().Count() == 1)
        {
            return false;
        }

        int Digit(int length)
        {
            var sum = 0;
            for (var i = 0; i < length; i++)
            {
                sum += (cpf[i] - '0') * (length + 1 - i);
            }

            return sum % 11 < 2 ? 0 : 11 - sum % 11;
        }

        return cpf[9] - '0' == Digit(9) && cpf[10] - '0' == Digit(10);
    }
}
