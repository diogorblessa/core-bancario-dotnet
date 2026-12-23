using System.Globalization;

using CoreBanking.RegulatoryReporting.Worker.Api;

using Microsoft.Extensions.Logging;

namespace CoreBanking.RegulatoryReporting.Worker.Reporting;

// One report for one reference date. For now it only reads what the report needs and logs it; the position, the
// validations, the XML and the upload come next.
public sealed partial class ReportJob(CoreBankingApiClient api, ILogger<ReportJob> logger)
{
    // "Empréstimos a receber" in the ledger. The worker cannot see Ledger.Contracts, so the code is repeated here.
    private const string LoansReceivableCode = "1.6.1";

    public async Task<ReportOutcome> RunAsync(DateOnly referenceDate, CancellationToken ct)
    {
        var period = referenceDate.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        var periodClosed = await api.IsPeriodClosedAsync(period, ct);
        var loans = await api.GetLoansAsync(referenceDate, ct);
        var ledgerBalance = await api.GetAccountBalanceAsync(LoansReceivableCode, referenceDate, ct);

        LogFetched(logger, referenceDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), periodClosed, loans.Count, loans.Sum(loan => loan.Outstanding), ledgerBalance);

        return new ReportOutcome(Succeeded: true, ObjectKey: null, Errors: []);
    }

    [LoggerMessage(Level = LogLevel.Information, Message =
        "Report data for {ReferenceDate}: period closed {PeriodClosed}, {LoanCount} loans, outstanding {Outstanding}, ledger balance {LedgerBalance}")]
    private static partial void LogFetched(
        ILogger logger, string referenceDate, bool periodClosed, int loanCount, decimal outstanding, decimal ledgerBalance);
}
