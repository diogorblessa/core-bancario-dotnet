using System.Collections.Concurrent;
using System.Diagnostics;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Trace;

namespace CoreBanking.Testing.Observability;

// One exported span. Text has everything that would reach the backend as text: name, tags, status and events.
public sealed record CapturedSpan(
    string TraceId, string SpanId, string ParentSpanId, string Source, string Name,
    ActivityKind Kind, ActivityStatusCode Status, string Text)
{
    public static CapturedSpan From(Activity activity) => new(
        activity.TraceId.ToHexString(),
        activity.SpanId.ToHexString(),
        activity.ParentSpanId.ToHexString(),
        activity.Source.Name,
        activity.DisplayName,
        activity.Kind,
        activity.Status,
        string.Join(
            '\n',
            activity.TagObjects.Concat(activity.Events.SelectMany(e => e.Tags)).Select(tag => $"{tag.Key}={tag.Value}")
                .Prepend(activity.StatusDescription)
                .Prepend(activity.DisplayName)));
}

// One exported log line. Text has everything that would reach the backend: message, fields, scopes and exception.
public sealed record CapturedLog(string TraceId, LogLevel Level, string Text)
{
    // The scopes exist only while the line is being written, so this runs inside the processor.
    public static CapturedLog From(LogRecord log)
    {
        List<string?> text = [log.FormattedMessage, log.Body, log.Exception?.ToString()];
        text.AddRange(log.Attributes?.Select(field => $"{field.Key}={field.Value}") ?? []);
        log.ForEachScope(
            (scope, lines) =>
            {
                foreach (var field in scope)
                {
                    lines.Add($"{field.Key}={field.Value}");
                }
            },
            text);

        return new CapturedLog(log.TraceId.ToHexString(), log.LogLevel, string.Join('\n', text));
    }
}

// Keeps in memory what a host would export, after its own filters and sampler. Activity listeners are global to the
// process, so it also sees spans of other tests: look for a trace id, never for "the only span".
public sealed class TelemetryCapture
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    private readonly ConcurrentQueue<CapturedSpan> _spans = new();

    private readonly ConcurrentQueue<CapturedLog> _logs = new();

    public IReadOnlyCollection<CapturedSpan> Spans => _spans;

    public IReadOnlyCollection<CapturedLog> Logs => _logs;

    // For ConfigureTestServices. It only adds to the host's providers: a host without OpenTelemetry captures nothing.
    public void AddTo(IServiceCollection services) => services
        .ConfigureOpenTelemetryTracerProvider(traces =>
            traces.AddProcessor(new SimpleActivityExportProcessor(new Exporter<Activity>(a => _spans.Enqueue(CapturedSpan.From(a))))))
        .ConfigureOpenTelemetryLoggerProvider(logs =>
            logs.AddProcessor(new SimpleLogRecordExportProcessor(new Exporter<LogRecord>(l => _logs.Enqueue(CapturedLog.From(l))))));

    // The server's span ends after the client already has the response, so a test must wait for it.
    public async Task<CapturedSpan> WaitForSpanAsync(Func<CapturedSpan, bool> match, CancellationToken ct)
    {
        var waited = Stopwatch.StartNew();
        while (true)
        {
            if (_spans.FirstOrDefault(match) is { } span)
            {
                return span;
            }

            if (waited.Elapsed > Timeout)
            {
                throw new TimeoutException($"The span did not show up in {Timeout.TotalSeconds:0} seconds.");
            }

            await Task.Delay(50, ct);
        }
    }

    private sealed class Exporter<T>(Action<T> keep) : BaseExporter<T>
        where T : class
    {
        public override ExportResult Export(in Batch<T> batch)
        {
            foreach (var item in batch)
            {
                keep(item);
            }

            return ExportResult.Success;
        }
    }
}
