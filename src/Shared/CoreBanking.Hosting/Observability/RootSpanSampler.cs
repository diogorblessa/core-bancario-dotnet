using System.Diagnostics;

using OpenTelemetry.Trace;

namespace CoreBanking.Hosting.Observability;

// Decides for the first span of a trace. A call to another system (kind Client) that starts one has no request or
// message around it, such as the outbox relay's query of every second: without this rule those would bury the rest.
public sealed class RootSpanSampler : Sampler
{
    public override SamplingResult ShouldSample(in SamplingParameters samplingParameters) =>
        new(samplingParameters.Kind == ActivityKind.Client ? SamplingDecision.Drop : SamplingDecision.RecordAndSample);
}
