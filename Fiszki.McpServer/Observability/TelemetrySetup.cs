using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Fiszki.McpServer.Observability;

/// <summary>
/// Collects the MCP server's metrics with OpenTelemetry and serves them to Prometheus at <c>/metrics</c>, and sends
/// its traces over OTLP, for the local monitoring stack (change add-local-observability, design D1 to D7).
/// </summary>
/// <remarks>
/// The website has its own copy of this setup: the two hosts share only Fiszki.Services and Fiszki.Database
/// (design D8). Metrics are on only in the Development and Test environments; traces also need
/// <see cref="OtlpEndpointSetting"/>, set only by the <c>http-telemetry</c> launch profile (design D6).
/// <c>/metrics</c> needs no access token: only <c>/mcp</c> requires authorization, and it carries no Fiszki data.
/// </remarks>
public static class TelemetrySetup
{
    public const string ServiceName = "fiszki-mcp-server";
    public const string MetricsPath = "/metrics";

    /// <summary>The runtime meter built into .NET 9 and later: memory, GC, thread pool, CPU time.</summary>
    public const string RuntimeMeter = "System.Runtime";

    /// <summary>
    /// The MCP SDK's ActivitySource and Meter (2.4.0): one span per MCP request with <c>mcp.method.name</c> and
    /// <c>gen_ai.tool.name</c>, and the <c>mcp.server.operation.duration</c> and <c>mcp.server.session.duration</c>
    /// instruments.
    /// </summary>
    public const string McpSdkTelemetry = "Experimental.ModelContextProtocol";

    /// <summary>PostgreSQL commands, with the SQL text and parameter placeholders but no parameter values.</summary>
    public const string NpgsqlSource = "Npgsql";

    /// <summary>
    /// The standard OpenTelemetry setting for where to send traces. The OTLP exporter reads it from configuration;
    /// here its presence also switches tracing on.
    /// </summary>
    public const string OtlpEndpointSetting = "OTEL_EXPORTER_OTLP_ENDPOINT";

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
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddMeter(RuntimeMeter, McpSdkTelemetry)
                .AddPrometheusExporter());

        if (IsTracingEnabled(builder.Environment, builder.Configuration))
        {
            telemetry.WithTracing(tracing => tracing
                // Prometheus collects every few seconds: no trace for that (design D4).
                .AddAspNetCoreInstrumentation(options =>
                    options.Filter = context => !context.Request.Path.StartsWithSegments(MetricsPath))
                .AddHttpClientInstrumentation()
                .AddSource(McpSdkTelemetry, NpgsqlSource)
                // Batched in the background: a request never waits for the exporter, and what cannot be sent
                // (stack not running) is dropped. No enrichment: no headers (so no access token) and no bodies.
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
