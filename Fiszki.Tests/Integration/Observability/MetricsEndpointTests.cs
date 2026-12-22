using System.Net;
using FluentAssertions;
using Fiszki.Tests.Integration.OAuth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Fiszki.Tests.Integration.Observability;

/// <summary>
/// The website's <c>/metrics</c> endpoint for the local monitoring stack (spec observability; change
/// add-local-observability, task 2.2).
/// </summary>
public class MetricsEndpointTests : IClassFixture<FiszkiWebApplicationFactory>
{
    private readonly FiszkiWebApplicationFactory _factory;

    public MetricsEndpointTests(FiszkiWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task InTheTestEnvironment_MetricsAreServedAsPrometheusText()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync(Metrics.Path);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/plain");
        var text = await response.Content.ReadAsStringAsync();
        text.Should().Contain("# TYPE ");
        text.Should().Contain("dotnet_process_memory_working_set_bytes", "the runtime meter is collected");
        text.Should().Contain("dotnet_gc_collections_total");
        text.Should().Contain("dotnet_thread_pool_thread_count");
    }

    [Fact]
    public async Task APageRequest_IsRecordedWithItsRouteTemplateAndStatusCode()
    {
        using var client = _factory.CreateClient();

        (await client.GetAsync("/login")).StatusCode.Should().Be(HttpStatusCode.OK);

        var lines = await Metrics.ScrapeUntilAsync(client, lines => lines.Any(IsLoginRequest));
        lines.Where(IsLoginRequest).Should().NotBeEmpty(
            "the request is labelled with its route template and status code");
    }

    private static bool IsLoginRequest(string line) =>
        line.StartsWith("http_server_request_duration_seconds_count{", StringComparison.Ordinal)
        && line.Contains("http_route=\"/login\"", StringComparison.Ordinal)
        && line.Contains("http_response_status_code=\"200\"", StringComparison.Ordinal);

    [Fact]
    public async Task CollectingMetrics_IsNotCountedAsHttpTraffic()
    {
        using var client = _factory.CreateClient();
        for (var i = 0; i < 3; i++)
        {
            (await client.GetAsync(Metrics.Path)).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        // Make sure the request metrics have been recorded at all before looking for what must not be there.
        await client.GetAsync("/login");
        var lines = await Metrics.ScrapeUntilAsync(client, lines => lines.Any(l => l.Contains("http_route=\"/login\"")));

        lines.Where(l => l.StartsWith("http_server_", StringComparison.Ordinal))
            .Should().NotContain(l => l.Contains("http_route=\"/metrics\""));
    }

    [Fact]
    public async Task OAuthQueryValues_DoNotAppearInTheMetrics()
    {
        using var client = _factory.CreateClient();
        const string clientId = "metrics-client-7f3a91";
        const string state = "metrics-state-c42e08";

        await client.GetAsync($"/connect/authorize?client_id={clientId}&state={state}&response_type=code");
        var lines = await Metrics.ScrapeUntilAsync(client, lines => lines.Any(l => l.Contains("http_route=\"/connect/authorize\"")));

        var text = string.Join('\n', lines);
        text.Should().NotContain(clientId).And.NotContain(state);
    }
}

/// <summary>The local development run, which is also how the browser tests start the website (test mode).</summary>
public class MetricsInDevelopmentTests : IClassFixture<MetricsInDevelopmentTests.DevelopmentTestModeFactory>
{
    public sealed class DevelopmentTestModeFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("TestMode", "true");
        }
    }

    private readonly DevelopmentTestModeFactory _factory;

    public MetricsInDevelopmentTests(DevelopmentTestModeFactory factory) => _factory = factory;

    [Fact]
    public async Task InTheDevelopmentEnvironment_MetricsAreServed()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync(Metrics.Path);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Contain("# TYPE ");
    }
}

/// <summary>The deployed website: no metrics, whatever database it uses.</summary>
public class NoMetricsInProductionTests : IClassFixture<ProductionLikeWebApplicationFactory>
{
    private readonly ProductionLikeWebApplicationFactory _factory;

    public NoMetricsInProductionTests(ProductionLikeWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task InProduction_MetricsAreNotServed()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });

        var response = await client.GetAsync(Metrics.Path);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync()).Should().NotContain("# TYPE");
    }
}

/// <summary>Test mode switches on the in-memory database, not telemetry: production stays without metrics.</summary>
public class NoMetricsInProductionWithTestDatabaseTests
    : IClassFixture<NoMetricsInProductionWithTestDatabaseTests.ProductionTestModeFactory>
{
    public sealed class ProductionTestModeFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("TestMode", "true");
        }
    }

    private readonly ProductionTestModeFactory _factory;

    public NoMetricsInProductionWithTestDatabaseTests(ProductionTestModeFactory factory) => _factory = factory;

    [Fact]
    public async Task InProductionWithTheTestDatabase_MetricsAreNotServed()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });

        var response = await client.GetAsync(Metrics.Path);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync()).Should().NotContain("# TYPE");
    }
}

internal static class Metrics
{
    public const string Path = "/metrics";

    /// <summary>
    /// Reads <c>/metrics</c> until <paramref name="ready"/> holds or five seconds pass, and returns the last
    /// lines read. ASP.NET Core records a request's metrics after the response, and the exporter briefly caches
    /// its output, so a scrape right after a request may not show it yet.
    /// </summary>
    public static async Task<IReadOnlyList<string>> ScrapeUntilAsync(HttpClient client, Func<IReadOnlyList<string>, bool> ready)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (true)
        {
            var lines = (await client.GetStringAsync(Path)).Split('\n');
            if (ready(lines) || DateTime.UtcNow > deadline)
            {
                return lines;
            }
            await Task.Delay(200);
        }
    }
}
