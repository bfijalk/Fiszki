using OpenTelemetry.Exporter;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Fiszki.McpServer.Observability;

/// <summary>
/// Collects the MCP server's metrics with OpenTelemetry and serves them to Prometheus at <c>/metrics</c>, and sends
/// its traces over OTLP, for the local monitoring stack (change add-local-observability, design D1 to D7). Sends
/// its logs over OTLP wherever a logs endpoint is configured (change add-log-export, design D1 to D3).
/// </summary>
/// <remarks>
/// The website has its own copy of this setup: the two hosts share only Fiszki.Services and Fiszki.Database
/// (design D8). Metrics are on only in the Development and Test environments; traces also need
/// <see cref="OtlpEndpointSetting"/>, set only by the <c>http-telemetry</c> launch profile (design D6). Logs are sent
/// in any environment, the deployed server included, but only when <see cref="OtlpLogsEndpointSetting"/> is set
/// (change add-log-export, design D2).
/// <c>/metrics</c> needs no access token: only <c>/mcp</c> requires authorization, and it carries no Fiszki data.
/// </remarks>
public static class TelemetrySetup
{
    public const string ServiceName = "fiszki-mcp-server";
    public const string MetricsPath = "/metrics";

    /// <summary>The resource attribute that names the environment, on every record sent (add-log-export, D3).</summary>
    public const string EnvironmentAttribute = "deployment.environment.name";

    /// <summary>
    /// The standard OpenTelemetry setting for where to send logs. The OTLP exporter reads it from configuration; here
    /// its presence also switches log export on, in any environment (add-log-export, design D2). It is a signal
    /// setting of its own because <see cref="OtlpEndpointSetting"/> points to the trace store, which takes no logs.
    /// </summary>
    public const string OtlpLogsEndpointSetting = "OTEL_EXPORTER_OTLP_LOGS_ENDPOINT";

    /// <summary>When not set, logs go over HTTP/protobuf, which both log destinations accept (add-log-export, D2).</summary>
    public const string OtlpLogsProtocolSetting = "OTEL_EXPORTER_OTLP_LOGS_PROTOCOL";

    /// <summary>
    /// Headers for the log destination, such as the credentials of the deployed applications' destination, in the
    /// standard <c>key=value,key=value</c> form. Set outside the repository only (add-log-export, design D10).
    /// </summary>
    public const string OtlpLogsHeadersSetting = "OTEL_EXPORTER_OTLP_LOGS_HEADERS";

    /// <summary>The runtime meter built into .NET 9 and later: memory, GC, thread pool, CPU time.</summary>
    public const string RuntimeMeter = "System.Runtime";

    /// <summary>
    /// The MCP SDK's ActivitySource and Meter (2.4.0): one span per MCP request with <c>mcp.method.name</c> and
    /// <c>gen_ai.tool.name</c>, and the <c>mcp.server.operation.duration</c> and <c>mcp.server.session.duration</c>
    /// instruments.
    /// </summary>
    public const string McpSdkTelemetry = "Experimental.ModelContextProtocol";

    /// <summary>
    /// The standard OpenTelemetry setting for where to send traces. The OTLP exporter reads it from configuration;
    /// here its presence also switches tracing on.
    /// </summary>
    public const string OtlpEndpointSetting = "OTEL_EXPORTER_OTLP_ENDPOINT";

    public static bool IsEnabled(IHostEnvironment environment) =>
        environment.IsDevelopment() || environment.IsEnvironment("Test");

    public static bool IsTracingEnabled(IHostEnvironment environment, IConfiguration configuration) =>
        IsEnabled(environment) && !string.IsNullOrWhiteSpace(configuration[OtlpEndpointSetting]);

    /// <summary>
    /// True when <see cref="OtlpLogsEndpointSetting"/> holds an absolute HTTP or HTTPS address. Anything else counts as
    /// not configured, so that a mistyped setting stops the export instead of the application.
    /// </summary>
    public static bool IsLogExportEnabled(IConfiguration configuration) => LogsEndpoint(configuration) is not null;

    private static Uri? LogsEndpoint(IConfiguration configuration) =>
        Uri.TryCreate(configuration[OtlpLogsEndpointSetting]?.Trim(), UriKind.Absolute, out var endpoint)
        && (endpoint.Scheme == Uri.UriSchemeHttp || endpoint.Scheme == Uri.UriSchemeHttps)
            ? endpoint
            : null;

    public static WebApplicationBuilder AddFiszkiTelemetry(this WebApplicationBuilder builder)
    {
        var metricsAndTraces = IsEnabled(builder.Environment);
        var logExport = IsLogExportEnabled(builder.Configuration);
        if (!metricsAndTraces && !logExport)
        {
            return builder;
        }

        var telemetry = builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource
                .AddService(ServiceName)
                .AddAttributes([new(EnvironmentAttribute, builder.Environment.EnvironmentName)]));

        if (logExport)
        {
            telemetry.WithLogging(
                // The event name processor runs first, so the exported record carries the name as an attribute (D3).
                logging => logging
                    .AddProcessor(new LogEventNameProcessor())
                    .AddOtlpExporter(exporter => ConfigureLogExporter(exporter, builder.Configuration)),
                options =>
                {
                    // The rendered message is the log line in Grafana; its values go as attributes anyway. No scopes:
                    // they repeat request ids and paths the trace context already covers (add-log-export, D3).
                    options.IncludeFormattedMessage = true;
                    options.IncludeScopes = false;
                });
        }

        if (!metricsAndTraces)
        {
            return builder;
        }

        telemetry.WithMetrics(metrics => metrics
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
                .AddSource(McpSdkTelemetry)
                // Database commands with their SQL text and parameter placeholders, never the parameter values: the
                // stable package cannot record them (change move-database-to-azure-sql, design D6).
                .AddSqlClientInstrumentation()
                // Batched in the background: a request never waits for the exporter, and what cannot be sent
                // (stack not running) is dropped. No enrichment: no headers (so no access token) and no bodies.
                .AddOtlpExporter());
        }

        return builder;
    }

    /// <summary>
    /// Points the log exporter at <see cref="OtlpLogsEndpointSetting"/>, with <see cref="OtlpLogsHeadersSetting"/>.
    /// The exporter applies these signal-specific settings by itself only through <c>UseOtlpExporter</c>, which would
    /// configure every signal at once, so they are read here; the general settings meant for traces would otherwise
    /// send logs to the trace store (found during implementation, add-log-export, design D2).
    /// Loki and Grafana Cloud take OTLP logs over HTTP only, so HTTP/protobuf is the default here unless
    /// <see cref="OtlpLogsProtocolSetting"/> says <c>grpc</c>; with HTTP the endpoint is the full URL of the logs path.
    /// Batched in the background, like traces: a log call never waits for the exporter, and what cannot be sent is
    /// dropped (spec observability, "Applications keep working without the stack").
    /// </summary>
    private static void ConfigureLogExporter(OtlpExporterOptions exporter, IConfiguration configuration)
    {
        exporter.Endpoint = LogsEndpoint(configuration)!;
        exporter.Protocol = string.Equals(configuration[OtlpLogsProtocolSetting]?.Trim(), "grpc", StringComparison.OrdinalIgnoreCase)
            ? OtlpExportProtocol.Grpc
            : OtlpExportProtocol.HttpProtobuf;

        var headers = configuration[OtlpLogsHeadersSetting];
        if (!string.IsNullOrWhiteSpace(headers))
        {
            exporter.Headers = headers;
        }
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
