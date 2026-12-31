using System.Collections.Concurrent;
using System.Diagnostics;

using Microsoft.Extensions.DependencyInjection;

using OpenTelemetry;
using OpenTelemetry.Trace;

namespace CoreBanking.Testing.Observability;

// One exported span. Text has everything that would reach the backend as text: name, tags, status and events.
public sealed record CapturedSpan(
    string TraceId, string SpanId, string ParentSpanId, string Source, string Name,
    ActivityKind Kind, ActivityStatusCode Status, string Text);

// Keeps in memory what a host would export, after its own filters and sampler. Activity listeners are global to the
// process, so it also sees spans of other tests: look for a trace id, never for "the only span".
public sealed class TelemetryCapture
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    private readonly ConcurrentQueue<CapturedSpan> _spans = new();

    public IReadOnlyCollection<CapturedSpan> Spans => _spans;

    // For ConfigureTestServices. It only adds to the host's provider: a host without OpenTelemetry captures nothing.
    public void AddTo(IServiceCollection services) =>
        services.ConfigureOpenTelemetryTracerProvider(traces =>
            traces.AddProcessor(new SimpleActivityExportProcessor(new SpanExporter(_spans))));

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

    private sealed class SpanExporter(ConcurrentQueue<CapturedSpan> spans) : BaseExporter<Activity>
    {
        public override ExportResult Export(in Batch<Activity> batch)
        {
            foreach (var activity in batch)
            {
                spans.Enqueue(new CapturedSpan(
                    activity.TraceId.ToHexString(),
                    activity.SpanId.ToHexString(),
                    activity.ParentSpanId.ToHexString(),
                    activity.Source.Name,
                    activity.DisplayName,
                    activity.Kind,
                    activity.Status,
                    TextOf(activity)));
            }

            return ExportResult.Success;
        }

        private static string TextOf(Activity activity) => string.Join(
            '\n',
            activity.TagObjects.Concat(activity.Events.SelectMany(e => e.Tags)).Select(tag => $"{tag.Key}={tag.Value}")
                .Prepend(activity.StatusDescription)
                .Prepend(activity.DisplayName));
    }
}
