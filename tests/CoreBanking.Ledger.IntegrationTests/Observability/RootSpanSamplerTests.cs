using System.Diagnostics;

using CoreBanking.Hosting.Observability;

using OpenTelemetry.Trace;

namespace CoreBanking.Ledger.IntegrationTests.Observability;

public sealed class RootSpanSamplerTests
{
    // A root client span is a call with no request or message around it: the relay's query of every second and the
    // periodic cleanups.
    [Theory]
    [InlineData(ActivityKind.Client, SamplingDecision.Drop)]
    [InlineData(ActivityKind.Server, SamplingDecision.RecordAndSample)]
    [InlineData(ActivityKind.Internal, SamplingDecision.RecordAndSample)]
    [InlineData(ActivityKind.Consumer, SamplingDecision.RecordAndSample)]
    public void RootSpan_IsKeptUnlessItIsAClientCall(ActivityKind kind, SamplingDecision expected)
    {
        var parameters = new SamplingParameters(default, ActivityTraceId.CreateRandom(), "any", kind);

        Assert.Equal(expected, new RootSpanSampler().ShouldSample(parameters).Decision);
    }
}
