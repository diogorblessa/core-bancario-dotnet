using System.Text.Json;

using CoreBanking.RegulatoryReporting.Worker.Reporting;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CoreBanking.RegulatoryReporting.Worker.Hosting;

// --reference-date: one report, then the process ends. The exit code is what an external scheduler (cron, Kubernetes
// CronJob, EventBridge) reads: 0 when the report went out, 1 otherwise.
public sealed partial class RunOnceService(
    string referenceDateText, IServiceScopeFactory scopes, IHostApplicationLifetime lifetime, ILogger<RunOnceService> logger)
    : BackgroundService
{
    // camelCase names, as in the API's JSON.
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // 1 until the job succeeds, so a Ctrl+C in the middle does not end with 0.
        Environment.ExitCode = 1;
        try
        {
            // Only the parse: an ArgumentException from the job is a failed run, not a bad argument.
            DateOnly referenceDate;
            try
            {
                referenceDate = ReferenceDate.Parse(referenceDateText);
            }
            catch (ArgumentException ex)
            {
                LogInvalidReferenceDate(logger, ex.Message);

                return;
            }

            await using var scope = scopes.CreateAsyncScope();
            var outcome = await scope.ServiceProvider.GetRequiredService<ReportJob>().RunAsync(referenceDate, stoppingToken);
            if (outcome.Succeeded)
            {
                Environment.ExitCode = 0;
            }
            else
            {
                await Console.Out.WriteLineAsync(FailureJson(referenceDate, outcome.Errors));
            }
        }
        catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
        {
            // An exception that escapes ExecuteAsync is logged by the host, but the exit code would depend on the host's
            // settings. Logged here, the code stays 1.
            LogRunFailed(logger, ex);
        }
        finally
        {
            lifetime.StopApplication();
        }
    }

    // Why the report was not sent, on standard output for whoever ran the command. The log has the same errors, one
    // line each; this is the single line a script can parse.
    public static string FailureJson(DateOnly referenceDate, IReadOnlyList<ValidationError> errors) =>
        JsonSerializer.Serialize(new { referenceDate, errors }, Json);

    [LoggerMessage(Level = LogLevel.Error, Message = "Invalid --reference-date: {Reason}")]
    private static partial void LogInvalidReferenceDate(ILogger logger, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "Report run failed")]
    private static partial void LogRunFailed(ILogger logger, Exception exception);
}
