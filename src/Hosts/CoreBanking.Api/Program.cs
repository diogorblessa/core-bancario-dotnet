using System.Text.Json.Serialization;

using CoreBanking.Api.Endpoints;
using CoreBanking.Api.ErrorHandling;
using CoreBanking.Api.Json;
using CoreBanking.Ledger.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHealthChecks();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddLedgerModule(builder.Configuration);
builder.Services.AddSingleton<HandlerRunner>();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<LedgerExceptionHandler>();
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

app.MapHealthChecks("/health");
app.MapLedgerEndpoints();

app.Run();
