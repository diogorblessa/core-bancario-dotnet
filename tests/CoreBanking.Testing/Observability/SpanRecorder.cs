using System.Collections.Concurrent;
using System.Diagnostics;

namespace CoreBanking.Testing.Observability;

// For tests without a host: listens to the given sources and keeps every span they finish, as OpenTelemetry would.
public sealed class SpanRecorder : IDisposable
{
    private readonly ConcurrentQueue<CapturedSpan> _spans = new();

    private readonly ActivityListener _listener;

    public SpanRecorder(params string[] sources)
    {
        _listener = new ActivityListener
        {
            ShouldListenTo = source => sources.Contains(source.Name),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity => _spans.Enqueue(CapturedSpan.From(activity)),
        };
        ActivitySource.AddActivityListener(_listener);
    }

    public IReadOnlyCollection<CapturedSpan> Spans => _spans;

    public void Dispose() => _listener.Dispose();
}
