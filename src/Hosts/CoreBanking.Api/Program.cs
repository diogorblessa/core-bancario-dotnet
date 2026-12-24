using System.Reflection;
using System.Text.Json.Serialization;

using CoreBanking.Api.Endpoints;
using CoreBanking.Api.ErrorHandling;
using CoreBanking.Api.Json;
using CoreBanking.Api.OpenApi;
using CoreBanking.Credit.Infrastructure;
using CoreBanking.Ledger.Infrastructure;
using CoreBanking.Ledger.Infrastructure.Persistence;

using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.DependencyInjection.Extensions;

var builder = WebApplication.CreateBuilder(args);

// "ready" checks run only on /health/ready. The check opens a connection to the ledger database.
builder.Services.AddHealthChecks().AddDbContextCheck<LedgerDbContext>(tags: ["ready"]);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddLedgerModule(builder.Configuration);
builder.Services.AddCreditModule(builder.Configuration);
builder.Services.AddSingleton<HandlerRunner>();
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
{
    // Routing rejects these before any endpoint runs and sets only the status; UseStatusCodePages writes the body.
    // Errors from the exception handlers and IdempotencyFilter already carry their own code.
    var code = context.ProblemDetails.Status switch
    {
        StatusCodes.Status404NotFound => "request.route_not_found",
        StatusCodes.Status405MethodNotAllowed => "request.method_not_allowed",
        StatusCodes.Status415UnsupportedMediaType => "request.unsupported_media_type",
        _ => null,
    };

    if (code is not null)
    {
        context.ProblemDetails.Extensions.TryAdd("code", code);
    }
});
builder.Services.AddExceptionHandler<CreditExceptionHandler>();
builder.Services.AddExceptionHandler<LedgerExceptionHandler>();

// A body or parameter the API cannot read throws BadHttpRequestException in every environment (by default only in
// Development), so LedgerExceptionHandler answers it with the same ProblemDetails as any other error.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
builder.Services.ConfigureHttpJsonOptions(options =>
{
    // Enums as text ("Debit", like the outbox events) and amounts always with 2 decimal places.
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    options.SerializerOptions.Converters.Add(new TwoDecimalPlacesConverter());
});
builder.Services.AddOpenApi(options => options.AddSchemaTransformer<ContractSchemaTransformer>());

// The build starts this program to write the document (Microsoft.Extensions.ApiDescription.Server). Without this, the
// outbox relay and the other background services would run during the build.
if (Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider")
{
    builder.Services.RemoveAll<IHostedService>();
}

var app = builder.Build();

app.UseExceptionHandler();

// An error response without a body (404 of an unknown route, 405, 415) becomes a ProblemDetails.
app.UseStatusCodePages();

// Model binding reads the body before endpoint filters run. Buffering lets IdempotencyFilter read a POST body again.
app.Use((context, next) =>
{
    if (HttpMethods.IsPost(context.Request.Method))
    {
        context.Request.EnableBuffering();
    }

    return next(context);
});

// Liveness runs no checks: the process answers, so it is alive. Readiness also needs the database.
app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });
app.MapLedgerEndpoints();
app.MapCreditEndpoints();

// Off by default: on in the compose and in Development.
if (app.Configuration.GetValue<bool>("OpenApi:Enabled"))
{
    app.MapOpenApi();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "CoreBanking.Api"));
}

app.Run();
