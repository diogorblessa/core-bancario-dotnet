using System.Text.Json.Serialization;

using CoreBanking.Api.Endpoints;
using CoreBanking.Api.ErrorHandling;
using CoreBanking.Api.Json;
using CoreBanking.Ledger.Infrastructure;
using CoreBanking.Ledger.Infrastructure.Persistence;

using Microsoft.AspNetCore.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);

// "ready" checks run only on /health/ready. The check opens a connection to the ledger database.
builder.Services.AddHealthChecks().AddDbContextCheck<LedgerDbContext>(tags: ["ready"]);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddLedgerModule(builder.Configuration);
builder.Services.AddSingleton<HandlerRunner>();
builder.Services.AddProblemDetails();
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

var app = builder.Build();

app.UseExceptionHandler();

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

app.Run();
