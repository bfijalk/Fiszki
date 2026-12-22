using System.Collections.ObjectModel;
using System.Diagnostics;
using FluentAssertions;
using Fiszki.Tests.Integration.OAuth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Trace;
using Xunit;

namespace Fiszki.Tests.Integration.Observability;

/// <summary>
/// Activity listeners are process-wide, so a host that traces also sees the spans of other hosts in the same test
/// run. These tests run apart from the others and only look at spans they can tell apart.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class TracingCollection
{
    public const string Name = "Tracing";
}

/// <summary>
/// The website in the Test environment with an OTLP endpoint configured (nothing listens there) and an in-memory
/// exporter added, with the OAuth test setup (client metadata documents from memory).
/// </summary>
public sealed class TracingWebApplicationFactory : OAuthWebApplicationFactory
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

/// <summary>Spec observability, "Traces in the Development and Test environments" and "No credentials in traces".</summary>
[Collection(TracingCollection.Name)]
public class TracingTests : IClassFixture<TracingWebApplicationFactory>
{
    private const string Callback = "https://callback.example.net/oauth";

    private readonly TracingWebApplicationFactory _factory;

    public TracingTests(TracingWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task APageRequest_IsTracedAsAServerSpanNamedByItsRoute()
    {
        using var client = _factory.CreateClient();

        await client.GetAsync("/login");

        var span = await WaitForSpanAsync(s => s.Kind == ActivityKind.Server && Tag(s, "http.route") == "/login");
        span.Should().NotBeNull("the request to /login is traced");
        span!.DisplayName.Should().Be("GET /login");
    }

    [Fact]
    public async Task CollectingMetrics_IsNotTraced()
    {
        using var client = _factory.CreateClient();

        await client.GetAsync(Metrics.Path);
        await client.GetAsync("/login");
        await WaitForSpanAsync(s => Tag(s, "http.route") == "/login");

        _factory.Spans.Snapshot().Should().NotContain(s => Tag(s, "url.path") == Metrics.Path);
    }

    [Fact]
    public async Task OAuthQueryValuesAndPasswords_DoNotAppearInAnySpan()
    {
        const string state = "trace-state-5b7e21";
        const string password = "trace-password-9d1c7e";
        var pkce = new PkceRequest();
        var authorizeUrl = pkce.AuthorizeUrl(_factory.PublishClient(redirectUris: Callback), Callback, state: state);
        using var browser = _factory.CreateBrowser();

        await browser.GetAsync(authorizeUrl);
        await OAuthPages.SignInAsync(browser, authorizeUrl, OAuthPages.SeededEmail, password);
        var signIn = await WaitForSpanAsync(s => s.Kind == ActivityKind.Server && s.DisplayName == "POST /oauth/signin");
        signIn.Should().NotBeNull("the sign-in form post is traced");

        var authorize = _factory.Spans.Snapshot()
            .FirstOrDefault(s => s.Kind == ActivityKind.Server && Tag(s, "url.path") == "/connect/authorize");
        authorize.Should().NotBeNull("the authorization request is traced");
        Tag(authorize!, "url.query").Should().Contain("state=Redacted", "query keys stay, their values are redacted");

        var recorded = _factory.Spans.Snapshot().Select(Describe).ToList();
        recorded.Should().NotContain(text => text.Contains(state), "query string values are redacted");
        recorded.Should().NotContain(text => text.Contains(pkce.Challenge), "query string values are redacted");
        recorded.Should().NotContain(text => text.Contains(password), "request bodies are not recorded");
    }

    private async Task<Activity?> WaitForSpanAsync(Func<Activity, bool> match)
    {
        // A server span ends after the response has been written, so it may arrive just after the response.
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

    private static string? Tag(Activity span, string key) => span.GetTagItem(key)?.ToString();

    /// <summary>Everything a span carries as text: its name, tags, events and baggage.</summary>
    private static string Describe(Activity span) =>
        string.Join('\n', new[] { span.DisplayName, span.OperationName }
            .Concat(span.TagObjects.Select(t => $"{t.Key}={t.Value}"))
            .Concat(span.Events.SelectMany(e => e.Tags.Select(t => $"{e.Name}:{t.Key}={t.Value}")))
            .Concat(span.Baggage.Select(b => $"{b.Key}={b.Value}")));
}

/// <summary>Spec observability, "Traces in the Development and Test environments" and "No traces outside ...".</summary>
[Collection(TracingCollection.Name)]
public class NoTracingTests
{
    private sealed class HostFactory(string environment, string? otlpEndpoint) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(environment);
            builder.UseSetting("TestMode", "true");
            if (otlpEndpoint is not null)
            {
                builder.UseSetting("OTEL_EXPORTER_OTLP_ENDPOINT", otlpEndpoint);
            }
        }
    }

    [Theory]
    [InlineData("Test", null)]
    [InlineData("Development", null)]
    [InlineData("Production", TracingWebApplicationFactory.UnusedOtlpEndpoint)]
    public async Task WithoutAnOtlpEndpointOrOutsideDevelopmentAndTest_NothingIsTraced(string environment, string? otlpEndpoint)
    {
        await using var factory = new HostFactory(environment, otlpEndpoint);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });

        (await client.GetAsync("/login")).IsSuccessStatusCode.Should().BeTrue("the website runs as usual");

        factory.Services.GetService<TracerProvider>().Should().BeNull("no tracer provider is registered");
    }

    [Fact]
    public async Task WithAnOtlpEndpointInDevelopment_ATracerProviderIsRegistered()
    {
        await using var factory = new HostFactory("Development", TracingWebApplicationFactory.UnusedOtlpEndpoint);
        using var client = factory.CreateClient();

        (await client.GetAsync("/login")).IsSuccessStatusCode.Should().BeTrue("the website runs as usual");

        factory.Services.GetService<TracerProvider>().Should().NotBeNull();
    }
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
