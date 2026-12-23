using System.Xml.Linq;

using CoreBanking.RegulatoryReporting.Worker.Reporting;

namespace CoreBanking.RegulatoryReporting.Tests.Reporting;

// The documents are text on purpose: line numbers exist only in a document read from text, which is what a
// regulator would validate.
public class XsdValidatorTests
{
    private const string ValidXml = """
        <?xml version="1.0" encoding="utf-8"?>
        <CreditPositionReport xmlns="urn:corebanking:credit-position:v1">
          <Header>
            <ReferenceDate>2026-10-31</ReferenceDate>
            <InstitutionCode>00000000</InstitutionCode>
            <GeneratedAt>2026-11-05T09:30:00-03:00</GeneratedAt>
            <CustomerCount>1</CustomerCount>
            <TotalOutstanding>1234.50</TotalOutstanding>
          </Header>
          <Customer>
            <Document>52998224725</Document>
            <Name>Ana</Name>
            <Total>1234.50</Total>
            <DueUpTo90Days>1234.50</DueUpTo90Days>
            <DueOver90Days>0.00</DueOver90Days>
            <Overdue>0.00</Overdue>
            <Contract>
              <ContractId>0b6f3c52-8f1e-4a5d-9c27-3e4b5a6d7c81</ContractId>
              <GrantDate>2026-03-10</GrantDate>
              <Outstanding>1234.50</Outstanding>
              <DueUpTo90Days>1234.50</DueUpTo90Days>
              <DueOver90Days>0.00</DueOver90Days>
              <Overdue>0.00</Overdue>
            </Contract>
          </Customer>
        </CreditPositionReport>
        """;

    // Guards the tests below: a schema that refuses everything would make them pass.
    [Fact]
    public void ValidDocument_ReturnsNoErrors() =>
        Assert.Empty(XsdValidator.Validate(Parse(ValidXml)));

    [Fact]
    public void Validator_MissingRequiredElement_ReturnsErrorWithLine()
    {
        var xml = ValidXml.Replace("<Name>Ana</Name>", "", StringComparison.Ordinal);

        var error = Assert.Single(XsdValidator.Validate(Parse(xml)));

        // The validator notices the gap at the element that came instead of Name.
        Assert.Equal("xsd.invalid", error.Code);
        Assert.StartsWith($"Line {LineOf(xml, "<Total>")},", error.Message, StringComparison.Ordinal);
        Assert.Contains("Name", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Validator_CommaDecimal_ReturnsError()
    {
        var xml = ValidXml.Replace("<Total>1234.50</Total>", "<Total>1234,50</Total>", StringComparison.Ordinal);

        var error = Assert.Single(XsdValidator.Validate(Parse(xml)));

        Assert.Equal("xsd.invalid", error.Code);
        Assert.StartsWith($"Line {LineOf(xml, "<Total>")},", error.Message, StringComparison.Ordinal);
        Assert.Contains("1234,50", error.Message, StringComparison.Ordinal);
    }

    // In XSD, \d is any Unicode digit: these are Arabic-Indic digits, 11 of them. The pattern uses [0-9].
    [Fact]
    public void Validator_NonAsciiDigitsInDocument_ReturnsError()
    {
        const string arabicIndic = "\u0665\u0662\u0669\u0669\u0668\u0662\u0662\u0664\u0667\u0662\u0665";
        var xml = ValidXml.Replace("52998224725", arabicIndic, StringComparison.Ordinal);

        var error = Assert.Single(XsdValidator.Validate(Parse(xml)));

        Assert.Equal("xsd.invalid", error.Code);
        Assert.Contains("Document", error.Message, StringComparison.Ordinal);
    }

    private static XDocument Parse(string xml) => XDocument.Parse(xml, LoadOptions.SetLineInfo);

    // 1-based line of the first occurrence of the marker.
    private static int LineOf(string xml, string marker) =>
        xml[..xml.IndexOf(marker, StringComparison.Ordinal)].Count(c => c == '\n') + 1;
}
