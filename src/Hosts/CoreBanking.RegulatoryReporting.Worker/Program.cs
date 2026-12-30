using Amazon.S3;

using CoreBanking.Auth.Client;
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
    .Validate(options => !string.IsNullOrWhiteSpace(options.InstitutionCode), $"{ReportingOptions.Section}:InstitutionCode is required.")
    .ValidateOnStart();
builder.Services.AddOptions<S3Options>()
    .Bind(builder.Configuration.GetSection(S3Options.Section))
    .Validate(options => !string.IsNullOrWhiteSpace(options.BucketName), $"{S3Options.Section}:BucketName is required.")
    .ValidateOnStart();

// One S3 client for the process: it is thread-safe and keeps its connections. Credentials come from the SDK's chain
// (environment variables, profile, role). With S3:ServiceUrl it talks to the emulator; without it, to the real AWS.
builder.Services.AddSingleton<IAmazonS3>(services =>
{
    var s3 = services.GetRequiredService<IOptions<S3Options>>().Value;
    var config = new AmazonS3Config { ForcePathStyle = s3.ForcePathStyle };
    if (s3.ServiceUrl is not null)
    {
        config.ServiceURL = s3.ServiceUrl.ToString();
    }

    return new AmazonS3Client(config);
});

// Typed client: IHttpClientFactory reuses and rotates the connection handlers. The standard pipeline retries
// transient failures (5xx, 408, 429, network) with exponential backoff, with a timeout per attempt and in total, and
// a circuit breaker. Safe here because the worker only sends GETs.
var apiClient = builder.Services.AddHttpClient<CoreBankingApiClient>((services, http) =>
    http.BaseAddress = services.GetRequiredService<IOptions<CoreBankingApiOptions>>().Value.BaseUrl?.AsBaseAddress());
apiClient.AddStandardResilienceHandler();

// Added after the pipeline, so it runs inside each attempt: a Keycloak that is starting or restarting is retried too.
apiClient.AddClientCredentials("Auth");

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IReportStore, S3ReportStore>();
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
