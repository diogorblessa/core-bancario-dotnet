using System.Reflection;
using System.Text.Json.Serialization;

using CoreBanking.Reconciliation.Infrastructure;
using CoreBanking.Reconciliation.Infrastructure.Persistence;
using CoreBanking.Reconciliation.Service.Endpoints;
using CoreBanking.Reconciliation.Service.ErrorHandling;
using CoreBanking.Reconciliation.Service.Json;
using CoreBanking.Reconciliation.Service.OpenApi;

using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.DependencyInjection.Extensions;

// The reconciliation in its own process and database. It only composes the module: the behavior lives in
// CoreBanking.Reconciliation.*, and the ledger's data arrives only through RabbitMQ.
var builder = WebApplication.CreateBuilder(args);

// "ready" checks run only on /health/ready. The check opens a connection to the reconciliation database.
builder.Services.AddHealthChecks().AddDbContextCheck<ReconciliationDbContext>(tags: ["ready"]);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddReconciliationModule(builder.Configuration);
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
{
    // Routing rejects these before any endpoint runs and sets only the status; UseStatusCodePages writes the body.
    // Errors from ReconciliationExceptionHandler already carry their own code.
    var code = context.ProblemDetails.Status switch
    {
        StatusCodes.Status404NotFound => "request.route_not_found",
        StatusCodes.Status405MethodNotAllowed => "request.method_not_allowed",
        StatusCodes.Status415UnsupportedMediaType => "request.unsupported_media_type",

        // A form above the endpoint's size limit: the form reader sets 413 without throwing.
        StatusCodes.Status413PayloadTooLarge => "request.too_large",
        _ => null,
    };

    if (code is not null)
    {
        context.ProblemDetails.Extensions.TryAdd("code", code);
    }
});
builder.Services.AddExceptionHandler<ReconciliationExceptionHandler>();

// A form or parameter the service cannot read throws BadHttpRequestException in every environment (by default only
// in Development), so ReconciliationExceptionHandler answers it with the same ProblemDetails as any other error.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
builder.Services.ConfigureHttpJsonOptions(options =>
{
    // Statuses as text ("Matched") and amounts always with 2 decimal places, as in the ledger's API.
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    options.SerializerOptions.Converters.Add(new TwoDecimalPlacesConverter());
});
builder.Services.AddOpenApi(options => options.AddSchemaTransformer<ContractSchemaTransformer>());

// The build starts this program to write the document (Microsoft.Extensions.ApiDescription.Server). Without this, the
// RabbitMQ consumer and the inbox cleanup would run during the build.
if (Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider")
{
    builder.Services.RemoveAll<IHostedService>();
}

var app = builder.Build();

app.UseExceptionHandler();

// An error response without a body (404 of an unknown route, 405, 415) becomes a ProblemDetails.
app.UseStatusCodePages();

// Liveness runs no checks: the process answers, so it is alive. Readiness also needs the database.
app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });
app.MapReconciliationEndpoints();

// Off by default: on in the compose and in Development.
if (app.Configuration.GetValue<bool>("OpenApi:Enabled"))
{
    app.MapOpenApi();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "CoreBanking.Reconciliation.Service"));
}

app.Run();
