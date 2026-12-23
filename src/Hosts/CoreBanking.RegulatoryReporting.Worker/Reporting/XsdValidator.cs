using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;

namespace CoreBanking.RegulatoryReporting.Worker.Reporting;

// Checks a report against credit-position-v1.xsd before it leaves the worker: a file the regulator sends back
// costs a resend and the deadline.
public static class XsdValidator
{
    public const string Namespace = "urn:corebanking:credit-position:v1";

    // Compiled once: building the schema set is the expensive part. The worker validates one report at a time.
    private static readonly XmlSchemaSet Schemas = LoadSchemas();

    // Every problem at once, not only the first: with a handler, Validate reports and goes on instead of throwing.
    public static IReadOnlyList<ValidationError> Validate(XDocument document)
    {
        var errors = new List<ValidationError>();

        document.Validate(Schemas, (sender, e) => errors.Add(new ValidationError("xsd.invalid", Describe(sender, e))));

        return errors;
    }

    // The sender is the element or attribute being checked. It knows its line only when the document was read
    // from text with LoadOptions.SetLineInfo; a document built in memory has none.
    private static string Describe(object? sender, ValidationEventArgs e) =>
        sender is IXmlLineInfo line && line.HasLineInfo()
            ? $"Line {line.LineNumber}, position {line.LinePosition}: {e.Message}"
            : e.Message;

    private static XmlSchemaSet LoadSchemas()
    {
        // LogicalName in the .csproj fixes the resource name, so it does not depend on folders or the namespace.
        using var stream = typeof(XsdValidator).Assembly.GetManifestResourceStream("credit-position-v1.xsd")
            ?? throw new InvalidOperationException("Embedded schema credit-position-v1.xsd not found.");
        using var reader = XmlReader.Create(stream);

        var schemas = new XmlSchemaSet();
        schemas.Add(Namespace, reader);
        schemas.Compile();

        return schemas;
    }
}
