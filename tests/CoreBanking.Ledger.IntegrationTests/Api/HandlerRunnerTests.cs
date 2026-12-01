using CoreBanking.Api.ErrorHandling;
using CoreBanking.Ledger.Application.Abstractions;

using Microsoft.Extensions.DependencyInjection;

namespace CoreBanking.Ledger.IntegrationTests.Api;

// No database here: a scoped probe stands in for the handler and its DbContext.
public sealed class HandlerRunnerTests
{
    [Fact]
    public async Task Conflict_RetriesWithHandlerFromNewScope()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var services = new ServiceCollection().AddScoped<ScopedProbe>().BuildServiceProvider();
        var runner = new HandlerRunner(services.GetRequiredService<IServiceScopeFactory>());
        var seen = new List<ScopedProbe>();

        var result = await runner.RunAsync<ScopedProbe, string>(
            (probe, _) =>
            {
                seen.Add(probe);

                return seen.Count < 3 ? throw new ConcurrencyConflictException() : Task.FromResult("ok");
            },
            ct);

        Assert.Equal("ok", result);
        Assert.Equal(3, seen.Distinct().Count());
        Assert.All(seen, probe => Assert.True(probe.Disposed));
    }

    [Fact]
    public async Task ConflictOnEveryAttempt_ThrowsAfterThreeAttempts()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var services = new ServiceCollection().AddScoped<ScopedProbe>().BuildServiceProvider();
        var runner = new HandlerRunner(services.GetRequiredService<IServiceScopeFactory>());
        var attempts = 0;

        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => runner.RunAsync<ScopedProbe>(
            (_, _) =>
            {
                attempts++;

                throw new ConcurrencyConflictException();
            },
            ct));

        Assert.Equal(3, attempts);
    }

    private sealed class ScopedProbe : IDisposable
    {
        public bool Disposed { get; private set; }

        public void Dispose() => Disposed = true;
    }
}
