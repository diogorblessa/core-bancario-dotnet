using CoreBanking.RegulatoryReporting.Worker.Api;
using CoreBanking.RegulatoryReporting.Worker.Hosting;
using CoreBanking.RegulatoryReporting.Worker.Reporting;
using CoreBanking.RegulatoryReporting.Worker.Storage;

using Microsoft.Extensions.Options;

// The regulatory report worker. It talks to the core only through the API's HTTP endpoints.
// With --reference-date <yyyy-MM-dd> it runs once and exits with 0 or 1; without it, it runs on a schedule.
var builder = Host.CreateApplicationBuilder(args);

// A missing or relative BaseUrl stops the process at startup, not at the first call.
builder.Services.AddOptions<CoreBankingApiOptions>()
    .Bind(builder.Configuration.GetSection(CoreBankingApiOptions.Section))
    .Validate(
        options => options.BaseUrl is { IsAbsoluteUri: true } url && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps),
        $"{CoreBankingApiOptions.Section}:BaseUrl must be an absolute http or https URL.")
    .ValidateOnStart();
builder.Services.AddOptions<ReportingOptions>()
    .Bind(builder.Configuration.GetSection(ReportingOptions.Section))
    .Validate(options => options.Interval > TimeSpan.Zero, $"{ReportingOptions.Section}:Interval must be positive.")
    .ValidateOnStart();

// Typed client: IHttpClientFactory reuses and rotates the connection handlers. The standard pipeline retries
// transient failures (5xx, 408, 429, network) with exponential backoff, with a timeout per attempt and in total, and
// a circuit breaker. Safe here because the worker only sends GETs.
builder.Services.AddHttpClient<CoreBankingApiClient>((services, http) =>
        http.BaseAddress = services.GetRequiredService<IOptions<CoreBankingApiOptions>>().Value.BaseUrl)
    .AddStandardResilienceHandler();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IReportStore, NullReportStore>();
builder.Services.AddTransient<ReportJob>();

// The command-line provider turns --reference-date 2026-10-31 into the key "reference-date".
var referenceDate = builder.Configuration["reference-date"];
if (referenceDate is null)
{
    builder.Services.AddHostedService<ScheduledReportService>();
}
else
{
    builder.Services.AddHostedService(services => ActivatorUtilities.CreateInstance<RunOnceService>(services, referenceDate));
}

// The process exits with Environment.ExitCode, which RunOnceService sets.
builder.Build().Run();
