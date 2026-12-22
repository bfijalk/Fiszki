using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Net;
using FluentAssertions;
using Fiszki.Database;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Trace;
using Xunit;

namespace Fiszki.McpServer.Tests;

/// <summary>
/// The MCP server's metrics and traces for the local monitoring stack (spec observability; change
/// add-local-observability, task 4.3).
/// </summary>
public class MetricsEndpointTests : IClassFixture<McpServerFactory>
{
    private readonly McpServerFactory _factory;

    public MetricsEndpointTests(McpServerFactory factory) => _factory = factory;

    [Fact]
    public async Task WithoutAToken_MetricsAreServedAsPrometheusText()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/metrics");

        response.StatusCode.Should().Be(HttpStatusCode.OK, "/metrics needs no access token");
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/plain");
        (await response.Content.ReadAsStringAsync()).Should().Contain("# TYPE ").And.Contain("dotnet_process_memory_working_set_bytes");
    }

    [Fact]
    public async Task TheMcpEndpoint_StillRequiresAToken()
    {
        using var client = _factory.CreateClient();

        var response = await McpHttp.InitializeAsync(client, token: null);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task AfterAToolCall_TheMcpOperationDurationIsServed()
    {
        var (userId, _) = await _factory.AddUserAsync();
        using var client = _factory.CreateClient();

        await ToolCalls.CallAsync(client, McpServerFactory.Token(userId), "get_leaderboard", new { });

        var deadline = DateTime.UtcNow.AddSeconds(5);
        string text;
        do
        {
            text = await client.GetStringAsync("/metrics");
        }
        while (!text.Contains("mcp_server_operation_duration") && DateTime.UtcNow < deadline && await Delay());

        // The series the Fiszki dashboard reads (monitoring/grafana/dashboards/fiszki.json). The SDK labels it with the
        // MCP method only; the tool name is on the span (see TracingTests).
        text.Split('\n').Where(line => line.StartsWith("mcp_server_operation_duration", StringComparison.Ordinal))
            .Should().Contain(line =>
                line.StartsWith("mcp_server_operation_duration_seconds_count{", StringComparison.Ordinal)
                && line.Contains("mcp_method_name=\"tools/call\"", StringComparison.Ordinal),
            "the MCP SDK's meter is collected, labelled with the method");
    }

    private static async Task<bool> Delay()
    {
        await Task.Delay(200);
        return true;
    }
}

/// <summary>
/// The MCP server as deployed: production environment, an OTLP endpoint configured anyway, PostgreSQL replaced by
/// an in-memory database so that it starts without one.
/// </summary>
public sealed class ProductionMcpServerFactory : McpServerFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseEnvironment("Production");
        builder.UseSetting("OTEL_EXPORTER_OTLP_ENDPOINT", TracingMcpServerFactory.UnusedOtlpEndpoint);
        builder.ConfigureTestServices(services =>
        {
            foreach (var descriptor in services.Where(d =>
                         d.ServiceType == typeof(DbContextOptions<FiszkiDbContext>) ||
                         d.ServiceType == typeof(DbContextOptions) ||
                         (d.ServiceType.IsGenericType && d.ServiceType.GetGenericTypeDefinition() == typeof(IDbContextOptionsConfiguration<>)))
                     .ToList())
            {
                services.Remove(descriptor);
            }
            services.AddDbContext<FiszkiDbContext>(o => o.UseInMemoryDatabase("mcp-production-" + Guid.NewGuid()));
        });
    }
}

public class NoTelemetryInProductionTests : IClassFixture<ProductionMcpServerFactory>
{
    private readonly ProductionMcpServerFactory _factory;

    public NoTelemetryInProductionTests(ProductionMcpServerFactory factory) => _factory = factory;

    [Fact]
    public async Task InProduction_MetricsAreNotServedAndNothingIsTraced()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/metrics");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        _factory.Services.GetService<TracerProvider>().Should().BeNull("no traces, even with an OTLP endpoint configured");
    }
}

/// <summary>
/// The MCP server in the Test environment with an OTLP endpoint configured (nothing listens there) and an
/// in-memory exporter added.
/// </summary>
public sealed class TracingMcpServerFactory : McpServerFactory
{
    /// <summary>Port 1 is not served: the OTLP export fails, as when the monitoring stack is not running.</summary>
    public const string UnusedOtlpEndpoint = "http://127.0.0.1:1";

    public LockedCollection<Activity> Spans { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("OTEL_EXPORTER_OTLP_ENDPOINT", UnusedOtlpEndpoint);
        builder.ConfigureTestServices(services =>
            services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddInMemoryExporter(Spans)));
    }
}

public class TracingTests : IClassFixture<TracingMcpServerFactory>
{
    private readonly TracingMcpServerFactory _factory;

    public TracingTests(TracingMcpServerFactory factory) => _factory = factory;

    [Fact]
    public async Task AToolCall_IsTracedWithItsMethodAndToolName_AndNoSpanCarriesTheToken()
    {
        var (userId, _) = await _factory.AddUserAsync();
        var token = McpServerFactory.Token(userId);
        using var client = _factory.CreateClient();

        var answer = await ToolCalls.CallAsync(client, token, "get_leaderboard", new { });
        answer.IsError.Should().BeFalse();

        var span = await WaitForSpanAsync(s =>
            s.GetTagItem("mcp.method.name")?.ToString() == "tools/call"
            && s.GetTagItem("gen_ai.tool.name")?.ToString() == "get_leaderboard");
        span.Should().NotBeNull("the tool call is traced with its method and tool name");
        span!.Source.Name.Should().Be("Experimental.ModelContextProtocol");

        _factory.Spans.Snapshot().Should().Contain(s => s.Kind == ActivityKind.Server && s.DisplayName.StartsWith("POST /mcp"),
            "the HTTP request carrying the call is traced too");
        _factory.Spans.Snapshot().Select(Describe).Should().NotContain(text => text.Contains(token),
            "no span records the access token");
    }

    [Fact]
    public async Task CollectingMetrics_IsNotTraced()
    {
        using var client = _factory.CreateClient();

        await client.GetAsync("/metrics");
        await McpHttp.InitializeAsync(client, token: null);
        await WaitForSpanAsync(s => s.Kind == ActivityKind.Server && s.DisplayName.StartsWith("POST /mcp"));

        _factory.Spans.Snapshot().Should().NotContain(s => s.GetTagItem("url.path") as string == "/metrics");
    }

    private async Task<Activity?> WaitForSpanAsync(Func<Activity, bool> match)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            var span = _factory.Spans.Snapshot().FirstOrDefault(match);
            if (span is not null)
            {
                return span;
            }
            await Task.Delay(50);
        }
        return null;
    }

    private static string Describe(Activity span) =>
        string.Join('\n', new[] { span.DisplayName, span.OperationName }
            .Concat(span.TagObjects.Select(t => $"{t.Key}={t.Value}"))
            .Concat(span.Events.SelectMany(e => e.Tags.Select(t => $"{e.Name}:{t.Key}={t.Value}")))
            .Concat(span.Baggage.Select(b => $"{b.Key}={b.Value}")));
}

/// <summary>A collection the in-memory exporter can add to from any thread while a test reads it.</summary>
public sealed class LockedCollection<T> : Collection<T>
{
    private readonly object _gate = new();

    public IReadOnlyList<T> Snapshot()
    {
        lock (_gate)
        {
            return Items.ToList();
        }
    }

    protected override void InsertItem(int index, T item)
    {
        lock (_gate)
        {
            base.InsertItem(index, item);
        }
    }

    protected override void ClearItems()
    {
        lock (_gate)
        {
            base.ClearItems();
        }
    }
}
