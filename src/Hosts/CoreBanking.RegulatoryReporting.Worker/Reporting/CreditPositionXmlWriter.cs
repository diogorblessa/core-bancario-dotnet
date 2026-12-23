using System.Globalization;
using System.Xml.Linq;

namespace CoreBanking.RegulatoryReporting.Worker.Reporting;

// Turns the positions into the credit-position-v1 XML. Element order follows the XSD's sequences. Every value is
// formatted here with InvariantCulture, so the file is the same on any machine (pt-BR would write 1234,50).
public static class CreditPositionXmlWriter
{
    private static readonly XNamespace Ns = XsdValidator.Namespace;

    public static XDocument Write(ReportHeader header, IReadOnlyList<CustomerCreditPosition> positions) =>
        new(
            new XDeclaration("1.0", "utf-8", null),
            new XElement(Ns + "CreditPositionReport",
                new XElement(Ns + "Header",
                    new XElement(Ns + "ReferenceDate", Date(header.ReferenceDate)),
                    new XElement(Ns + "InstitutionCode", header.InstitutionCode),
                    new XElement(Ns + "GeneratedAt", header.GeneratedAt.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture)),
                    new XElement(Ns + "CustomerCount", positions.Count.ToString(CultureInfo.InvariantCulture)),
                    new XElement(Ns + "TotalOutstanding", Amount(positions.Sum(position => position.Total)))),
                positions.Select(Customer)));

    private static XElement Customer(CustomerCreditPosition position) =>
        new(Ns + "Customer",
            new XElement(Ns + "Document", position.Document),
            new XElement(Ns + "Name", position.Name),
            new XElement(Ns + "Total", Amount(position.Total)),
            new XElement(Ns + "DueUpTo90Days", Amount(position.DueUpTo90Days)),
            new XElement(Ns + "DueOver90Days", Amount(position.DueOver90Days)),
            new XElement(Ns + "Overdue", Amount(position.Overdue)),
            position.Contracts.Select(Contract));

    private static XElement Contract(LoanSnapshot loan) =>
        new(Ns + "Contract",
            new XElement(Ns + "ContractId", loan.ContractId.ToString("D")),
            new XElement(Ns + "GrantDate", Date(loan.GrantDate)),
            new XElement(Ns + "Outstanding", Amount(loan.Outstanding)),
            new XElement(Ns + "DueUpTo90Days", Amount(loan.DueUpTo90Days)),
            new XElement(Ns + "DueOver90Days", Amount(loan.DueOver90Days)),
            new XElement(Ns + "Overdue", Amount(loan.Overdue)));

    // Always a dot and two places, no thousands separator: 1234.5m → "1234.50".
    private static string Amount(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    private static string Date(DateOnly value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
