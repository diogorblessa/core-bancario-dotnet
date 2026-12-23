using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

using CoreBanking.RegulatoryReporting.Worker.Api;
using CoreBanking.RegulatoryReporting.Worker.Hosting;
using CoreBanking.RegulatoryReporting.Worker.Storage;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CoreBanking.RegulatoryReporting.Worker.Reporting;

// One report for one reference date: read from the API, build the positions, check them against the books and the
// XSD, and only then upload. Any error stops the run before the upload: a wrong file in the regulator's hands costs
// more than a late one.
public sealed partial class ReportJob(
    CoreBankingApiClient api, IReportStore reports, TimeProvider time, IOptions<ReportingOptions> options, ILogger<ReportJob> logger)
{
    // "Empréstimos a receber" in the ledger. The worker cannot see Ledger.Contracts, so the code is repeated here.
    private const string LoansReceivableCode = "1.6.1";

    // UTF-8 without a BOM: the sha256 sent with the file is over these exact bytes.
    private static readonly XmlWriterSettings WriterSettings = new() { Encoding = new UTF8Encoding(false), Indent = true };

    public async Task<ReportOutcome> RunAsync(DateOnly referenceDate, CancellationToken ct)
    {
        var date = referenceDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var periodClosed = await api.IsPeriodClosedAsync(referenceDate.ToString("yyyy-MM", CultureInfo.InvariantCulture), ct);
        var loans = await api.GetLoansAsync(referenceDate, ct);
        var ledgerBalance = await api.GetAccountBalanceAsync(LoansReceivableCode, referenceDate, ct);

        LogFetched(logger, date, periodClosed, loans.Count, loans.Sum(loan => loan.Outstanding), ledgerBalance);

        var positions = CreditPositionCalculator.Calculate(referenceDate, loans);
        var errors = ReportValidator.Validate(new ReportInput(referenceDate, periodClosed, ledgerBalance, positions));

        if (errors.Count == 0)
        {
            var generatedAt = ReportingClock.Now(time);
            var document = CreditPositionXmlWriter.Write(
                new ReportHeader(referenceDate, options.Value.InstitutionCode, generatedAt), positions);
            errors = XsdValidator.Validate(document);

            if (errors.Count == 0)
            {
                var key = await reports.UploadAsync(referenceDate, ToBytes(document), generatedAt, ct);
                LogUploaded(logger, date, key, positions.Count);

                return new ReportOutcome(Succeeded: true, ObjectKey: key, Errors: []);
            }
        }

        foreach (var error in errors)
        {
            LogRejected(logger, date, error.Code, error.Message);
        }

        return new ReportOutcome(Succeeded: false, ObjectKey: null, Errors: errors);
    }

    private static byte[] ToBytes(XDocument document)
    {
        using var stream = new MemoryStream();
        // The writer must be closed before reading the stream: it keeps the end of the document in its buffer.
        using (var writer = XmlWriter.Create(stream, WriterSettings))
        {
            document.Save(writer);
        }

        return stream.ToArray();
    }

    [LoggerMessage(Level = LogLevel.Information, Message =
        "Report data for {ReferenceDate}: period closed {PeriodClosed}, {LoanCount} loans, outstanding {Outstanding}, ledger balance {LedgerBalance}")]
    private static partial void LogFetched(
        ILogger logger, string referenceDate, bool periodClosed, int loanCount, decimal outstanding, decimal ledgerBalance);

    [LoggerMessage(Level = LogLevel.Information, Message = "Report for {ReferenceDate} uploaded as {ObjectKey}, {CustomerCount} customers")]
    private static partial void LogUploaded(ILogger logger, string referenceDate, string objectKey, int customerCount);

    [LoggerMessage(Level = LogLevel.Error, Message = "Report for {ReferenceDate} rejected: {Code} {Reason}")]
    private static partial void LogRejected(ILogger logger, string referenceDate, string code, string reason);
}
