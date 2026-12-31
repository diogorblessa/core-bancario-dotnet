using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace CoreBanking.Hosting.Observability;

public static class ObservabilityExtensions
{
    // Traces of the requests, their SQL and the messages. Personal data stays out by the libraries' defaults, which are
    // kept on purpose: query strings are redacted, and the HTTP and SQL spans have no exceptions or parameter values.
    // RabbitMQ.Client does record its exceptions, with the broker's reply, the exchange and the routing key.
    public static IHostApplicationBuilder AddCoreBankingObservability(this IHostApplicationBuilder builder, string serviceName)
    {
        var telemetry = builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(serviceName))
            .WithTracing(traces => traces
                // A caller that did not record its own trace (flag 00) does not turn ours off.
                .SetSampler(new ParentBasedSampler(new RootSpanSampler(), remoteParentNotSampled: new RootSpanSampler()))
                // The health checks run every few seconds. Dropping the request also drops the SQL inside it.
                .AddAspNetCoreInstrumentation(options =>
                    options.Filter = context => !context.Request.Path.StartsWithSegments("/health"))
                .AddSqlClientInstrumentation()
                // The modules' own spans, and the ones RabbitMQ.Client creates for each publish and each delivery.
                .AddSource("CoreBanking.*", "RabbitMQ.Client.Publisher", "RabbitMQ.Client.Subscriber"))
            // Only the modules' own metrics. The queues are measured by RabbitMQ itself.
            .WithMetrics(metrics => metrics.AddMeter("CoreBanking.*"))
            // Another destination for the same lines: the console keeps its own. The scopes carry the Idempotency-Key.
            .WithLogging(configureBuilder: null, configureOptions: logs =>
            {
                logs.IncludeScopes = true;
                logs.IncludeFormattedMessage = true;
            });

        // The standard OpenTelemetry variable. Without it nothing is sent, but the spans still exist, so the logs carry
        // the same TraceId from the request to the consumer.
        if (!string.IsNullOrEmpty(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
        {
            telemetry.UseOtlpExporter();
        }

        return builder;
    }
}
