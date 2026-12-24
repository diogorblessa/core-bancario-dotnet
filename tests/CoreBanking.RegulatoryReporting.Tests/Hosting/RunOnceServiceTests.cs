using CoreBanking.RegulatoryReporting.Worker.Hosting;
using CoreBanking.RegulatoryReporting.Worker.Reporting;
using CoreBanking.RegulatoryReporting.Worker.Storage;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CoreBanking.RegulatoryReporting.Tests.Hosting;

public class RunOnceServiceTests
{
    // One line of JSON, camelCase, for whoever ran the command (a scheduler, a pipeline, a person in the terminal).
    [Fact]
    public void FailureJson_HasReferenceDateAndEveryError()
    {
        var json = RunOnceService.FailureJson(new DateOnly(2026, 10, 31),
        [
            new ValidationError("period.not_closed", "Period 2026-10 is not closed."),
            new ValidationError("report.empty", "No customer."),
        ]);

        Assert.Equal(
            """{"referenceDate":"2026-10-31","errors":[{"code":"period.not_closed","message":"Period 2026-10 is not closed."},{"code":"report.empty","message":"No customer."}]}""",
            json);
    }

    // Before, any ArgumentException from the job was logged as a bad --reference-date, without the exception: the
    // operator went looking at the wrong thing.
    [Fact]
    public async Task JobThrowsArgumentException_IsLoggedAsRunFailedWithTheException()
    {
        var api = FakeApiHandler.Client(new FakeApiHandler(_ => throw new ArgumentException("Simulated failure inside the job.")));
        await using var services = new ServiceCollection()
            .AddSingleton(new ReportJob(
                api, new UnusedReportStore(), TimeProvider.System, Options.Create(new ReportingOptions()), NullLogger<ReportJob>.Instance))
            .BuildServiceProvider();
        var logger = new ListLogger();
        var service = new RunOnceService(
            "2026-10-31", services.GetRequiredService<IServiceScopeFactory>(), new NoOpLifetime(), logger);

        try
        {
            await service.StartAsync(TestContext.Current.CancellationToken);
            await service.ExecuteTask!;
            Assert.Equal(1, Environment.ExitCode);
        }
        finally
        {
            // The service sets the process's exit code; the test run must not keep it.
            Environment.ExitCode = 0;
        }

        var entry = Assert.Single(logger.Entries);
        Assert.Equal("Report run failed", entry.Message);
        Assert.IsType<ArgumentException>(entry.Exception);
    }

    [Fact]
    public async Task InvalidReferenceDate_IsLoggedAsSuch_WithoutRunningTheJob()
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        var logger = new ListLogger();
        var service = new RunOnceService(
            "2026-10-30", services.GetRequiredService<IServiceScopeFactory>(), new NoOpLifetime(), logger);

        try
        {
            await service.StartAsync(TestContext.Current.CancellationToken);
            await service.ExecuteTask!;
            Assert.Equal(1, Environment.ExitCode);
        }
        finally
        {
            Environment.ExitCode = 0;
        }

        Assert.StartsWith("Invalid --reference-date: ", Assert.Single(logger.Entries).Message, StringComparison.Ordinal);
    }

    private sealed class ListLogger : ILogger<RunOnceService>
    {
        public List<(string Message, Exception? Exception)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((formatter(state, exception), exception));
    }

    private sealed class NoOpLifetime : IHostApplicationLifetime
    {
        public CancellationToken ApplicationStarted => CancellationToken.None;

        public CancellationToken ApplicationStopping => CancellationToken.None;

        public CancellationToken ApplicationStopped => CancellationToken.None;

        public void StopApplication()
        {
        }
    }

    private sealed class UnusedReportStore : IReportStore
    {
        public Task<bool> ExistsForPeriodAsync(DateOnly referenceDate, CancellationToken ct) => throw new NotSupportedException();

        public Task<string> UploadAsync(DateOnly referenceDate, byte[] content, DateTimeOffset generatedAt, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
