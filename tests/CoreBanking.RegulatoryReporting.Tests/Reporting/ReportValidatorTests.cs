using System.Globalization;

using CoreBanking.RegulatoryReporting.Worker.Reporting;

namespace CoreBanking.RegulatoryReporting.Tests.Reporting;

public class ReportValidatorTests
{
    private static readonly DateOnly ReferenceDate = new(2026, 10, 31);

    private static readonly Guid Ana = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid Bruno = Guid.Parse("00000000-0000-0000-0000-0000000000b2");

    [Fact]
    public void ValidInput_ReturnsNoErrors()
    {
        var ana = Position(Ana, "52998224725", upTo90: 100.00m, over90: 200.00m, overdue: 50.00m);
        var bruno = Position(Bruno, "11144477735", upTo90: 100.00m, over90: 0m, overdue: 0m);

        Assert.Empty(ReportValidator.Validate(Input(ledgerBalance: 450.00m, ana, bruno)));
    }

    [Fact]
    public void OpenPeriod_ReturnsPeriodNotClosed()
    {
        var ana = Position(Ana, "52998224725", upTo90: 100.00m, over90: 0m, overdue: 0m);
        var input = Input(ledgerBalance: 100.00m, ana) with { PeriodClosed = false };

        var error = Assert.Single(ReportValidator.Validate(input));

        Assert.Equal("period.not_closed", error.Code);
        Assert.Contains("2026-10", error.Message);
    }

    [Fact]
    public void LedgerBalanceDiffers_ReturnsMismatchWithBothValues()
    {
        // Positions add up to 1234.56; the ledger says 1000.00, as after a reversed grant.
        var input = Input(ledgerBalance: 1000.00m, Position(Ana, "52998224725", upTo90: 1234.56m, over90: 0m, overdue: 0m));

        // Under pt-BR, so the dot in the message proves InvariantCulture; the first assert proves pt-BR took effect.
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("pt-BR");
        ValidationError error;
        try
        {
            Assert.Equal("1,50", 1.5m.ToString("0.00", CultureInfo.CurrentCulture));
            error = Assert.Single(ReportValidator.Validate(input));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }

        Assert.Equal("position.ledger_mismatch", error.Code);
        Assert.Contains("1234.56", error.Message);
        Assert.Contains("1000.00", error.Message);
    }

    [Fact]
    public void InvalidDocument_ReturnsErrorWithCustomerIdNotCpf()
    {
        var input = Input(ledgerBalance: 100.00m, Position(Ana, "11111111111", upTo90: 100.00m, over90: 0m, overdue: 0m));

        var error = Assert.Single(ReportValidator.Validate(input));

        Assert.Equal("customer.invalid_document", error.Code);
        Assert.Contains(Ana.ToString(), error.Message);
        // The message goes to the log: no personal data in it.
        Assert.DoesNotContain("11111111111", error.Message);
    }

    // A name registered before the ledger refused these characters. XML cannot hold them: without this check the
    // writer throws while saving and the run ends with no list of errors.
    [Theory]
    [InlineData('\u0001')]
    [InlineData('\uFFFF')]
    [InlineData('\uD800')]
    public void NameWithCharacterXmlCannotHold_ReturnsInvalidNameWithCustomerId(char invalid)
    {
        var ana = Position(Ana, "52998224725", upTo90: 100.00m, over90: 0m, overdue: 0m) with { Name = $"Ana{invalid}Teste" };

        var error = Assert.Single(ReportValidator.Validate(Input(ledgerBalance: 100.00m, ana)));

        Assert.Equal("customer.invalid_name", error.Code);
        Assert.Contains(Ana.ToString(), error.Message);
        // The message goes to the log: not the name itself.
        Assert.DoesNotContain("Teste", error.Message);
    }

    [Fact]
    public void NameWithAccentsTabAndCharacterOutsideBmp_ReturnsNoErrors()
    {
        // Tab is valid in XML 1.0, and "𝒜" is a surrogate pair: neither stops the writer.
        var ana = Position(Ana, "52998224725", upTo90: 100.00m, over90: 0m, overdue: 0m) with { Name = "Zoë\tÑúñez 𝒜" };

        Assert.Empty(ReportValidator.Validate(Input(ledgerBalance: 100.00m, ana)));
    }

    [Fact]
    public void NegativeAmount_ReturnsOneErrorPerCustomer()
    {
        // Two negative buckets on the same customer: one error, naming the customer.
        var input = Input(ledgerBalance: -30.00m, Position(Ana, "52998224725", upTo90: -10.00m, over90: -20.00m, overdue: 0m));

        var error = Assert.Single(ReportValidator.Validate(input));

        Assert.Equal("position.negative_amount", error.Code);
        Assert.Contains(Ana.ToString(), error.Message);
    }

    // The total is the contracts' outstanding; the buckets come from each contract's installments. If the API ever
    // split them wrong, the file would show buckets that do not add up to the total.
    [Fact]
    public void TotalDiffersFromBuckets_ReturnsTotalMismatchWithCustomerId()
    {
        var ana = Position(Ana, "52998224725", upTo90: 100.00m, over90: 200.00m, overdue: 0m) with { Total = 300.01m };

        var error = Assert.Single(ReportValidator.Validate(Input(ledgerBalance: 300.01m, ana)));

        Assert.Equal("position.total_mismatch", error.Code);
        Assert.Contains(Ana.ToString(), error.Message);
    }

    // GET /loans is read page by page. A contract that moves between two reads can come twice (and another not at
    // all); the ledger check only catches it when the amounts differ.
    [Fact]
    public void SameContractTwice_ReturnsDuplicateContract()
    {
        var contractId = Guid.NewGuid();
        var ana = Position(Ana, "52998224725", upTo90: 100.00m, over90: 0m, overdue: 0m) with
        {
            Contracts = [Snapshot(contractId, Ana), Snapshot(contractId, Ana)],
        };

        var error = Assert.Single(ReportValidator.Validate(Input(ledgerBalance: 100.00m, ana)));

        Assert.Equal("position.duplicate_contract", error.Code);
        Assert.Contains(contractId.ToString(), error.Message);
    }

    [Fact]
    public void NoPositions_ReturnsReportEmpty()
    {
        var input = Input(ledgerBalance: 0m);

        var error = Assert.Single(ReportValidator.Validate(input));

        Assert.Equal("report.empty", error.Code);
    }

    [Fact]
    public void SeveralProblems_ReturnsAll()
    {
        // Open period, Ana's CPF invalid, Bruno's amount negative, and 95.00 against a ledger of 999.99.
        var ana = Position(Ana, "11111111111", upTo90: 100.00m, over90: 0m, overdue: 0m);
        var bruno = Position(Bruno, "11144477735", upTo90: -5.00m, over90: 0m, overdue: 0m);
        var input = Input(ledgerBalance: 999.99m, ana, bruno) with { PeriodClosed = false };

        var codes = ReportValidator.Validate(input).Select(e => e.Code).Order(StringComparer.Ordinal);

        Assert.Equal(
            ["customer.invalid_document", "period.not_closed", "position.ledger_mismatch", "position.negative_amount"],
            codes);
    }

    private static ReportInput Input(decimal ledgerBalance, params CustomerCreditPosition[] positions) =>
        new(ReferenceDate, PeriodClosed: true, ledgerBalance, positions);

    private static LoanSnapshot Snapshot(Guid contractId, Guid customerId) =>
        new(contractId, customerId, "Cliente", "52998224725", 50.00m, ReferenceDate.AddMonths(-1), 50.00m, 50.00m, 0m, 0m);

    // Total is the sum of the buckets, as CreditPositionCalculator builds it. Contracts are empty unless a test sets them.
    private static CustomerCreditPosition Position(Guid customerId, string document, decimal upTo90, decimal over90, decimal overdue) =>
        new(customerId, "Cliente", document, upTo90 + over90 + overdue, upTo90, over90, overdue, Contracts: []);
}
