using System.Globalization;

using CoreBanking.RegulatoryReporting.Worker.Api;
using CoreBanking.RegulatoryReporting.Worker.Reporting;
using CoreBanking.RegulatoryReporting.Worker.Storage;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CoreBanking.RegulatoryReporting.Worker.Hosting;

// No --reference-date: a cycle at startup and then every Reporting:Interval. Each cycle reports the latest closed month,
// if it has no report yet. A failed cycle is logged and tried again on the next one.
public sealed partial class ScheduledReportService(
    IServiceScopeFactory scopes, IOptions<ReportingOptions> options, TimeProvider time, ILogger<ScheduledReportService> logger)
    : BackgroundService
{
    // The ledger's calendar starts in 2026-01: no period before it can be closed.
    private static readonly DateOnly FirstPeriod = new(2026, 1, 1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.Interval, time);
        do
        {
            try
            {
                await RunCycleAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                // An exception that escapes a BackgroundService stops the host.
                LogCycleFailed(logger, ex);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    // Probes GET /periods/{yyyy-MM} from the month before today backwards: the first closed month is the latest one,
    // because the ledger closes months in order. Older months are not caught up.
    public static async Task<DateOnly?> FindReferenceDateAsync(
        CoreBankingApiClient api, IReportStore reports, DateOnly today, CancellationToken ct)
    {
        for (var month = new DateOnly(today.Year, today.Month, 1).AddMonths(-1); month >= FirstPeriod; month = month.AddMonths(-1))
        {
            if (!await api.IsPeriodClosedAsync(month.ToString("yyyy-MM", CultureInfo.InvariantCulture), ct))
            {
                continue;
            }

            var referenceDate = ReferenceDate.EndOfMonth(month);

            return await reports.ExistsForPeriodAsync(referenceDate, ct) ? null : referenceDate;
        }

        return null;
    }

    // A new scope per cycle: the typed HttpClient is transient, and holding one for the life of the process would
    // keep the same connection handler forever, without the factory's rotation.
    private async Task RunCycleAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;

        var referenceDate = await FindReferenceDateAsync(
            services.GetRequiredService<CoreBankingApiClient>(), services.GetRequiredService<IReportStore>(), ReportingClock.Today(time), ct);
        if (referenceDate is null)
        {
            LogNothingToReport(logger);
            return;
        }

        var outcome = await services.GetRequiredService<ReportJob>().RunAsync(referenceDate.Value, ct);
        LogCycleFinished(logger, referenceDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), outcome.Succeeded);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "No closed month without a report")]
    private static partial void LogNothingToReport(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Report for {ReferenceDate} finished, succeeded {Succeeded}")]
    private static partial void LogCycleFinished(ILogger logger, string referenceDate, bool succeeded);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Report cycle failed, retrying on the next cycle")]
    private static partial void LogCycleFailed(ILogger logger, Exception exception);
}
