using System.Diagnostics;
using FluentAssertions;
using Fiszki.Observability;
using Fiszki.Tests.Integration.OAuth;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenTelemetry.Trace;
using Xunit;

namespace Fiszki.Tests.Integration.Observability;

/// <summary>
/// Spec observability, "Logs sent to a configured log destination", "What a sent log record carries" and "Which
/// logs are sent" (change add-log-export, design D2 to D4).
/// </summary>
public class LoggingTests : IClassFixture<TestLoggingWebApplicationFactory>
{
    private const string Callback = "https://callback.example.net/oauth";

    private readonly TestLoggingWebApplicationFactory _factory;

    public LoggingTests(TestLoggingWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task ARefusedClientMetadataDocument_IsSentWithItsResourceMessageFieldsAndEventName()
    {
        var clientId = LoggingWebApplicationFactory.MissingClientId();
        using var browser = _factory.CreateBrowser();

        await browser.GetAsync(new PkceRequest().AuthorizeUrl(clientId, Callback));

        var log = await _factory.WaitForLogAsync(l => l.Attribute("ClientId") == clientId);
        log.Should().NotBeNull("the refusal is logged while the authorization request is handled");
        log!.EventName.Should().Be("ClientMetadataDocumentRefused");
        log.Attribute(LogEventNameProcessor.EventNameAttribute).Should().Be("ClientMetadataDocumentRefused",
            "the event name is sent as an attribute, since Loki keeps no record event name");
        log.EventId.Should().Be(5010);
        log.Level.Should().Be(LogLevel.Information);
        log.Message.Should().Contain(clientId, "the rendered message is sent");
        log.Attribute("Error").Should().NotBeNullOrEmpty("each value of the message is a field of its own");
        log.Resource.Should().Contain(TelemetrySetup.EnvironmentAttribute, "Test");
        log.Resource.Should().Contain("service.name", TelemetrySetup.ServiceName);
    }

    [Fact]
    public async Task FrameworkAndLibraryLogs_AreSentOnlyFromWarningUp()
    {
        using var browser = _factory.CreateBrowser();
        await browser.GetAsync(new PkceRequest().AuthorizeUrl(LoggingWebApplicationFactory.MissingClientId(), Callback));
        await browser.GetAsync("/login");

        var libraryLogs = _factory.Logs.Snapshot()
            .Where(l => l.Category.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)
                        || l.Category.StartsWith("OpenIddict", StringComparison.Ordinal)
                        || l.Category.StartsWith("System.Net.Http", StringComparison.Ordinal))
            .ToList();

        libraryLogs.Should().OnlyContain(l => l.Level >= LogLevel.Warning,
            "database commands and the OAuth server's request logs are not sent");
    }
}

/// <summary>Spec observability, "What a sent log record carries", scenario "Log inside a traced request".</summary>
[Collection(TracingCollection.Name)]
public class TracedLoggingTests : IClassFixture<TracedLoggingWebApplicationFactory>
{
    private const string Callback = "https://callback.example.net/oauth";

    private readonly TracedLoggingWebApplicationFactory _factory;

    public TracedLoggingTests(TracedLoggingWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task ALogWrittenWhileHandlingATracedRequest_CarriesThatRequestsTraceAndSpanIds()
    {
        var clientId = LoggingWebApplicationFactory.MissingClientId();
        using var browser = _factory.CreateBrowser();

        await browser.GetAsync(new PkceRequest().AuthorizeUrl(clientId, Callback));

        var log = await _factory.WaitForLogAsync(l => l.Attribute("ClientId") == clientId);
        log.Should().NotBeNull();
        log!.TraceId.Should().NotBe(default(ActivityTraceId));
        log.SpanId.Should().NotBe(default(ActivitySpanId));

        var deadline = DateTime.UtcNow.AddSeconds(5);
        Activity? request = null;
        while (request is null && DateTime.UtcNow < deadline)
        {
            request = _factory.Spans.Snapshot().FirstOrDefault(s =>
                s.Kind == ActivityKind.Server && s.TraceId == log.TraceId);
            if (request is null)
            {
                await Task.Delay(50);
            }
        }

        request.Should().NotBeNull("the record belongs to the trace of the request that wrote it");
        request!.GetTagItem("url.path").Should().Be("/connect/authorize");
    }
}

/// <summary>
/// Spec observability, "Logs sent to a configured log destination", scenarios "No logs endpoint configured" and
/// "Deployed application".
/// </summary>
[Collection(TracingCollection.Name)]
public class LogDestinationTests
{
    private const string Callback = "https://callback.example.net/oauth";

    [Fact]
    public async Task WithoutALogsEndpoint_NoLogIsSent()
    {
        await using var factory = new LoggingWebApplicationFactory("Test", logsEndpoint: false, tracesEndpoint: false);
        using var browser = factory.CreateBrowser();

        await browser.GetAsync(new PkceRequest().AuthorizeUrl(LoggingWebApplicationFactory.MissingClientId(), Callback));
        (await browser.GetAsync("/login")).IsSuccessStatusCode.Should().BeTrue("the website runs as usual");

        factory.Logs.Snapshot().Should().BeEmpty("no logging provider sends anything");
    }

    /// <summary>
    /// Guards design D2: the exporter would ignore the logs settings and follow the general endpoint meant for
    /// traces, or its own default, if the hosts did not set them on the log exporter themselves.
    /// </summary>
    [Fact]
    public async Task LogsGoToTheLogsEndpointWithItsHeaders_NotToTheTraceEndpoint()
    {
        await using var receiver = new OtlpLogReceiver();
        await using var factory = new LoggingWebApplicationFactory("Test", logsEndpoint: true, tracesEndpoint: true)
        {
            LogsEndpoint = receiver.Endpoint,
            LogsHeaders = "Authorization=Basic%20dGVzdDp0ZXN0",
        };
        using var browser = factory.CreateBrowser();

        await browser.GetAsync(new PkceRequest().AuthorizeUrl(LoggingWebApplicationFactory.MissingClientId(), Callback));

        var arrived = await receiver.WaitForAsync(
            r => System.Text.Encoding.UTF8.GetString(r.Body).Contains("ClientMetadataDocumentRefused"),
            TimeSpan.FromSeconds(15));
        arrived.Should().BeTrue("the batch with the refusal reaches the logs endpoint, its event name included");

        var request = receiver.Requests.Snapshot().First();
        request.Head.Should().StartWith("POST /otlp/v1/logs HTTP/1.1", "logs go over OTLP/HTTP to the full logs path");
        request.Head.Should().Contain("Content-Type: application/x-protobuf");
        request.Head.Should().Contain("Authorization: Basic dGVzdDp0ZXN0", "the headers setting is URL-decoded");
        System.Text.Encoding.UTF8.GetString(request.Body).Should().Contain(TelemetrySetup.ServiceName);
    }

    [Fact]
    public async Task AnEndpointThatIsNotAnAddress_SwitchesLogExportOffWithoutStoppingTheWebsite()
    {
        await using var factory = new LoggingWebApplicationFactory("Test", logsEndpoint: true, tracesEndpoint: false)
        {
            LogsEndpoint = "localhost:3100 (typo)",
        };
        using var browser = factory.CreateBrowser();

        (await browser.GetAsync("/login")).IsSuccessStatusCode.Should().BeTrue("the website runs as usual");
        await browser.GetAsync(new PkceRequest().AuthorizeUrl(LoggingWebApplicationFactory.MissingClientId(), Callback));

        factory.Logs.Snapshot().Should().BeEmpty("a mistyped endpoint counts as not configured");
    }

    [Fact]
    public async Task InProductionWithALogsEndpoint_LogsAreSentButNoTracesOrMetrics()
    {
        await using var factory = new LoggingWebApplicationFactory("Production", logsEndpoint: true, tracesEndpoint: true);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });

        (await client.GetAsync("/login")).IsSuccessStatusCode.Should().BeTrue("the website runs as usual");
        (await client.GetAsync(TelemetrySetup.MetricsPath)).StatusCode.Should().Be(System.Net.HttpStatusCode.NotFound);

        var log = await factory.WaitForLogAsync(l => l.Category.StartsWith("Fiszki", StringComparison.Ordinal));
        log.Should().NotBeNull("the application's own logs are sent from the production environment");
        log!.Resource.Should().Contain(TelemetrySetup.EnvironmentAttribute, "Production");
        factory.Services.GetService<TracerProvider>().Should().BeNull("traces stay off outside Development and Test");
        factory.Spans.Snapshot().Should().BeEmpty();
    }
}
