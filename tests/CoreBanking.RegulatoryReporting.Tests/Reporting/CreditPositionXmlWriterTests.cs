using System.Globalization;
using System.Xml.Linq;

using CoreBanking.RegulatoryReporting.Worker.Reporting;

namespace CoreBanking.RegulatoryReporting.Tests.Reporting;

public class CreditPositionXmlWriterTests
{
    private static readonly XNamespace Ns = "urn:corebanking:credit-position:v1";

    private static readonly ReportHeader Header = new(
        ReferenceDate: new DateOnly(2026, 10, 31),
        InstitutionCode: "00000000",
        GeneratedAt: new DateTimeOffset(2026, 11, 5, 9, 30, 0, TimeSpan.FromHours(-3)));

    [Fact]
    public void Generated_PassesXsd()
    {
        var document = CreditPositionXmlWriter.Write(Header, [Ana(), Bruno()]);

        Assert.Empty(XsdValidator.Validate(document));
    }

    [Fact]
    public void HeaderTotal_EqualsSumOfCustomers()
    {
        var document = CreditPositionXmlWriter.Write(Header, [Ana(), Bruno()]);

        var header = document.Root!.Element(Ns + "Header")!;
        Assert.Equal("2", header.Element(Ns + "CustomerCount")!.Value);
        Assert.Equal("1535.55", header.Element(Ns + "TotalOutstanding")!.Value);
        Assert.Equal(["1234.50", "301.05"], document.Root.Elements(Ns + "Customer").Select(c => c.Element(Ns + "Total")!.Value));
    }

    [Fact]
    public void Amounts_UseDotAndTwoDecimals()
    {
        var document = WithCulture("pt-BR", () => CreditPositionXmlWriter.Write(Header, [Ana()]));

        var customer = document.Root!.Element(Ns + "Customer")!;
        Assert.Equal("1234.50", customer.Element(Ns + "Total")!.Value);
        Assert.Equal("1234.50", customer.Element(Ns + "DueUpTo90Days")!.Value);
        Assert.Equal("0.00", customer.Element(Ns + "DueOver90Days")!.Value);
        Assert.Equal("1234.50", customer.Element(Ns + "Contract")!.Element(Ns + "Outstanding")!.Value);
    }

    [Fact]
    public void Dates_UseIsoFormat()
    {
        var document = WithCulture("pt-BR", () => CreditPositionXmlWriter.Write(Header, [Ana()]));

        var header = document.Root!.Element(Ns + "Header")!;
        Assert.Equal("2026-10-31", header.Element(Ns + "ReferenceDate")!.Value);
        Assert.Equal("2026-11-05T09:30:00-03:00", header.Element(Ns + "GeneratedAt")!.Value);
        Assert.Equal("2026-03-10", document.Descendants(Ns + "GrantDate").Single().Value);
    }

    // Runs the writer under another culture, then restores it. The first assert proves the culture took effect:
    // without it, a machine where pt-BR is missing would let the test pass for the wrong reason.
    private static XDocument WithCulture(string name, Func<XDocument> write)
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(name);
        try
        {
            Assert.Equal("1,50", 1.5m.ToString("0.00", CultureInfo.CurrentCulture));
            return write();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private static CustomerCreditPosition Ana()
    {
        var loan = Loan("00000000-0000-0000-0000-0000000000a1", "Ana", "52998224725", new DateOnly(2026, 3, 10), 1234.5m, 0m, 0m);

        return new CustomerCreditPosition(loan.CustomerId, "Ana", "52998224725", 1234.5m, 1234.5m, 0m, 0m, [loan]);
    }

    private static CustomerCreditPosition Bruno()
    {
        var first = Loan("00000000-0000-0000-0000-0000000000b2", "Bruno", "11144477735", new DateOnly(2026, 4, 1), 100m, 200m, 0m);
        var second = Loan("00000000-0000-0000-0000-0000000000b2", "Bruno", "11144477735", new DateOnly(2026, 6, 1), 0m, 0m, 1.05m);

        return new CustomerCreditPosition(first.CustomerId, "Bruno", "11144477735", 301.05m, 100m, 200m, 1.05m, [first, second]);
    }

    private static LoanSnapshot Loan(
        string customerId, string name, string document, DateOnly grantDate, decimal upTo90, decimal over90, decimal overdue) =>
        new(
            ContractId: Guid.NewGuid(),
            CustomerId: Guid.Parse(customerId),
            CustomerName: name,
            CustomerDocument: document,
            Principal: 2000.00m,
            GrantDate: grantDate,
            Outstanding: upTo90 + over90 + overdue,
            DueUpTo90Days: upTo90,
            DueOver90Days: over90,
            Overdue: overdue);
}
