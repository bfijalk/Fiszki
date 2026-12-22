using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Fiszki.Observability;

/// <summary>
/// Collects the website's metrics with OpenTelemetry and serves them to Prometheus at <c>/metrics</c>, and sends
/// its traces over OTLP, for the local monitoring stack (change add-local-observability, design D1 to D7).
/// </summary>
/// <remarks>
/// On only in the Development and Test environments, decided by the environment name and not by test mode:
/// <c>TestMode</c> can switch on the in-memory database in any environment, and the deployed website must not
/// collect or serve anything (spec observability, "No metrics outside the Development and Test environments").
/// Traces also need <see cref="OtlpEndpointSetting"/>, set only by the <c>http-telemetry</c> launch profile and
/// <c>test-mode.sh</c>: CI runs the website in the Development environment too, and must send nothing (design D6).
/// The MCP server has its own copy of this setup: the two hosts share only Fiszki.Services and Fiszki.Database
/// (design D8).
/// </remarks>
public static class TelemetrySetup
{
    public const string ServiceName = "fiszki-website";
    public const string MetricsPath = "/metrics";

    /// <summary>Blazor Server circuits: active, connected and their duration (.NET 10).</summary>
    public const string BlazorCircuitsMeter = "Microsoft.AspNetCore.Components.Server.Circuits";

    /// <summary>The runtime meter built into .NET 9 and later: memory, GC, thread pool, CPU time.</summary>
    public const string RuntimeMeter = "System.Runtime";

    /// <summary>
    /// The standard OpenTelemetry setting for where to send traces. The OTLP exporter reads it from configuration;
    /// here its presence also switches tracing on.
    /// </summary>
    public const string OtlpEndpointSetting = "OTEL_EXPORTER_OTLP_ENDPOINT";

    /// <summary>Blazor navigation and event handling (one trace per handled event) and circuit start (.NET 10).</summary>
    public static readonly string[] BlazorSources =
        ["Microsoft.AspNetCore.Components", "Microsoft.AspNetCore.Components.Server.Circuits"];

    /// <summary>PostgreSQL commands, with the SQL text and parameter placeholders but no parameter values.</summary>
    public const string NpgsqlSource = "Npgsql";

    public static bool IsEnabled(IHostEnvironment environment) =>
        environment.IsDevelopment() || environment.IsEnvironment("Test");

    public static bool IsTracingEnabled(IHostEnvironment environment, IConfiguration configuration) =>
        IsEnabled(environment) && !string.IsNullOrWhiteSpace(configuration[OtlpEndpointSetting]);

    public static WebApplicationBuilder AddFiszkiTelemetry(this WebApplicationBuilder builder)
    {
        if (!IsEnabled(builder.Environment))
        {
            return builder;
        }

        var telemetry = builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(ServiceName))
            .WithMetrics(metrics => metrics
                // On .NET 10 this enables every built-in ASP.NET Core meter: HTTP requests, Kestrel, SignalR,
                // routing, rate limiting and Blazor. The circuits meter is named again below because the spec
                // depends on it.
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddMeter(RuntimeMeter, BlazorCircuitsMeter)
                .AddPrometheusExporter());

        if (IsTracingEnabled(builder.Environment, builder.Configuration))
        {
            telemetry.WithTracing(tracing => tracing
                // Prometheus collects every few seconds from three targets: no trace for that (design D4).
                .AddAspNetCoreInstrumentation(options =>
                    options.Filter = context => !context.Request.Path.StartsWithSegments(MetricsPath))
                .AddHttpClientInstrumentation()
                .AddSource(BlazorSources)
                .AddSource(NpgsqlSource)
                // Batched in the background: a request never waits for the exporter, and what cannot be sent
                // (stack not running) is dropped. No enrichment: query values stay redacted, no headers or bodies.
                .AddOtlpExporter());
        }

        return builder;
    }

    /// <summary>
    /// Maps <c>/metrics</c> without authentication. Its own requests are left out of the HTTP metrics, so that
    /// Prometheus collecting every few seconds does not show up as traffic (design D4).
    /// </summary>
    public static WebApplication MapFiszkiMetrics(this WebApplication app)
    {
        if (!IsEnabled(app.Environment))
        {
            return app;
        }

        app.MapPrometheusScrapingEndpoint(MetricsPath).DisableHttpMetrics();
        return app;
    }
}
