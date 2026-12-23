using CoreBanking.RegulatoryReporting.Worker.Reporting;

namespace CoreBanking.RegulatoryReporting.Tests.Reporting;

public class CreditPositionCalculatorTests
{
    private static readonly DateOnly ReferenceDate = new(2026, 10, 31);

    private static readonly Guid Ana = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid Bruno = Guid.Parse("00000000-0000-0000-0000-0000000000b2");

    [Fact]
    public void TwoContractsSameCustomer_OnePositionSummingBoth()
    {
        var first = Loan(Ana, new DateOnly(2026, 3, 10), upTo90: 100.00m, over90: 200.00m, overdue: 0m);
        var second = Loan(Ana, new DateOnly(2026, 5, 20), upTo90: 50.00m, over90: 0m, overdue: 25.50m);

        var position = Assert.Single(CreditPositionCalculator.Calculate(ReferenceDate, [first, second]));

        Assert.Equal(Ana, position.CustomerId);
        Assert.Equal("Ana", position.Name);
        Assert.Equal("52998224725", position.Document);
        Assert.Equal(375.50m, position.Total);
        Assert.Equal(150.00m, position.DueUpTo90Days);
        Assert.Equal(200.00m, position.DueOver90Days);
        Assert.Equal(25.50m, position.Overdue);
        Assert.Equal([first, second], position.Contracts);
    }

    [Fact]
    public void ContractGrantedAfterReferenceDate_IsExcluded()
    {
        var granted = Loan(Ana, new DateOnly(2026, 11, 1), upTo90: 100.00m, over90: 0m, overdue: 0m);

        Assert.Empty(CreditPositionCalculator.Calculate(ReferenceDate, [granted]));
    }

    [Fact]
    public void SettledContract_IsExcluded()
    {
        // One customer, three contracts: granted after the reference date, settled before it, and alive.
        var future = Loan(Ana, new DateOnly(2026, 11, 5), upTo90: 300.00m, over90: 0m, overdue: 0m);
        var settled = Loan(Ana, new DateOnly(2026, 1, 15), upTo90: 0m, over90: 0m, overdue: 0m);
        var alive = Loan(Ana, new DateOnly(2026, 6, 1), upTo90: 80.00m, over90: 0m, overdue: 0m);

        var position = Assert.Single(CreditPositionCalculator.Calculate(ReferenceDate, [future, settled, alive]));

        Assert.Equal(80.00m, position.Total);
        Assert.Equal([alive], position.Contracts);
    }

    [Fact]
    public void Totals_EqualSumOfBuckets()
    {
        var loans = new[]
        {
            Loan(Ana, new DateOnly(2026, 2, 1), upTo90: 10.10m, over90: 20.20m, overdue: 30.30m),
            Loan(Ana, new DateOnly(2026, 4, 1), upTo90: 0.01m, over90: 0m, overdue: 99.99m),
            Loan(Bruno, new DateOnly(2026, 7, 1), upTo90: 1234.56m, over90: 789.01m, overdue: 0m),
        };

        var positions = CreditPositionCalculator.Calculate(ReferenceDate, loans);

        Assert.Equal(2, positions.Count);
        Assert.All(positions, p => Assert.Equal(p.DueUpTo90Days + p.DueOver90Days + p.Overdue, p.Total));
        Assert.Equal(loans.Sum(l => l.Outstanding), positions.Sum(p => p.Total));
    }

    [Fact]
    public void Positions_OrderedByDocument()
    {
        // Bruno's CPF sorts before Ana's, though Ana's contract comes first.
        var ana = Loan(Ana, new DateOnly(2026, 2, 1), upTo90: 10.00m, over90: 0m, overdue: 0m);
        var bruno = Loan(Bruno, new DateOnly(2026, 3, 1), upTo90: 20.00m, over90: 0m, overdue: 0m);

        var positions = CreditPositionCalculator.Calculate(ReferenceDate, [ana, bruno]);

        Assert.Equal(["11144477735", "52998224725"], positions.Select(p => p.Document));
    }

    [Fact]
    public void EmptyInput_ReturnsEmpty() =>
        Assert.Empty(CreditPositionCalculator.Calculate(ReferenceDate, []));

    // Outstanding is the sum of the buckets, as GET /loans returns it.
    private static LoanSnapshot Loan(Guid customerId, DateOnly grantDate, decimal upTo90, decimal over90, decimal overdue)
    {
        var (name, document) = customerId == Ana ? ("Ana", "52998224725") : ("Bruno", "11144477735");

        return new LoanSnapshot(
            ContractId: Guid.NewGuid(),
            CustomerId: customerId,
            CustomerName: name,
            CustomerDocument: document,
            Principal: 1000.00m,
            GrantDate: grantDate,
            Outstanding: upTo90 + over90 + overdue,
            DueUpTo90Days: upTo90,
            DueOver90Days: over90,
            Overdue: overdue);
    }
}
