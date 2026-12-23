using FluentAssertions;
using Fiszki.Database.Entities;
using Fiszki.McpServer.Observability;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Trace;
using Xunit;

namespace Fiszki.McpServer.Tests;

/// <summary>What the OTLP log exporter receives for one record, copied out of the reused <see cref="LogRecord"/>.</summary>
public sealed record CapturedLog(
    string Category,
    LogLevel Level,
    string? EventName,
    string? Message,
    IReadOnlyDictionary<string, string?> Attributes,
    string? ExceptionText,
    IReadOnlyDictionary<string, string?> Resource)
{
    public string? Attribute(string key) => Attributes.TryGetValue(key, out var value) ? value : null;

    /// <summary>Everything the record carries as text.</summary>
    public string Describe() =>
        string.Join('\n', new[] { Category, EventName, Message, ExceptionText }
            .Concat(Attributes.Select(a => $"{a.Key}={a.Value}"))
            .Concat(Resource.Select(a => $"{a.Key}={a.Value}"))
            .Where(text => text is not null));
}

/// <summary>Copies every exported log record into a collection the test reads.</summary>
public sealed class CapturingLogExporter(LockedCollection<CapturedLog> into) : BaseExporter<LogRecord>
{
    public override ExportResult Export(in Batch<LogRecord> batch)
    {
        var resource = (ParentProvider?.GetResource().Attributes ?? [])
            .GroupBy(a => a.Key)
            .ToDictionary(g => g.Key, g => g.Last().Value?.ToString());
        foreach (var record in batch)
        {
            into.Add(new CapturedLog(
                record.CategoryName ?? string.Empty,
#pragma warning disable CS0618 // LogLevel is the level the record was written at; Severity is derived from it.
                record.LogLevel,
#pragma warning restore CS0618
                record.EventId.Name,
                record.FormattedMessage,
                (record.Attributes ?? []).GroupBy(a => a.Key).ToDictionary(g => g.Key, g => g.Last().Value?.ToString()),
                record.Exception?.ToString(),
                resource));
        }
        return ExportResult.Success;
    }
}

/// <summary>Adds a logs endpoint where nothing listens and the capturing exporter to any MCP server factory.</summary>
internal static class LogCapture
{
    /// <summary>Port 1 is not served: the OTLP export fails, as when the monitoring stack is not running.</summary>
    public const string UnusedOtlpLogsEndpoint = "http://127.0.0.1:1/otlp/v1/logs";

    public static void Configure(IWebHostBuilder builder, LockedCollection<CapturedLog> into, bool logsEndpoint = true)
    {
        if (logsEndpoint)
        {
            builder.UseSetting(TelemetrySetup.OtlpLogsEndpointSetting, UnusedOtlpLogsEndpoint);
        }
        // Only takes effect when the server registers the logging provider. Synchronous, so a record is there as soon
        // as it is written.
        builder.ConfigureTestServices(services => services.ConfigureOpenTelemetryLoggerProvider(logging =>
            logging.AddProcessor(new SimpleLogRecordExportProcessor(new CapturingLogExporter(into)))));
    }

    public static async Task<CapturedLog?> WaitForAsync(LockedCollection<CapturedLog> logs, Func<CapturedLog, bool> match)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            var log = logs.Snapshot().FirstOrDefault(match);
            if (log is not null)
            {
                return log;
            }
            await Task.Delay(50);
        }
        return null;
    }
}

/// <summary>The MCP server in the Test environment with a logs endpoint (change add-log-export, design D8).</summary>
public sealed class LoggingMcpServerFactory : McpServerFactory
{
    public LockedCollection<CapturedLog> Logs { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        LogCapture.Configure(builder, Logs);
    }
}

/// <summary>The same without a logs endpoint.</summary>
public sealed class NoLogsEndpointMcpServerFactory : McpServerFactory
{
    public LockedCollection<CapturedLog> Logs { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        LogCapture.Configure(builder, Logs, logsEndpoint: false);
    }
}

/// <summary>The MCP server as deployed, with a logs endpoint configured.</summary>
public sealed class ProductionLoggingMcpServerFactory : ProductionMcpServerFactory
{
    public LockedCollection<CapturedLog> Logs { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        LogCapture.Configure(builder, Logs);
    }
}

/// <summary>
/// Spec observability, "Logs sent to a configured log destination" and "What a sent log record carries" (change
/// add-log-export, task 2.6).
/// </summary>
public class LoggingTests : IClassFixture<LoggingMcpServerFactory>
{
    private readonly LoggingMcpServerFactory _factory;

    public LoggingTests(LoggingMcpServerFactory factory) => _factory = factory;

    [Fact]
    public async Task AnAdministratorReadingAnotherUsersFlashcards_IsSentWithBothAccountIdsAsFields()
    {
        var (admin, _) = await _factory.AddUserAsync(UserRole.Admin);
        var (other, otherEmail) = await _factory.AddUserAsync();
        using var client = _factory.CreateClient();

        var answer = await ToolCalls.CallAsync(client, McpServerFactory.Token(admin), "get_user_flashcards", new { email = otherEmail });
        answer.IsError.Should().BeFalse(answer.Text);

        var log = await LogCapture.WaitForAsync(_factory.Logs, l => l.EventName == "AdministratorReadUserFlashcards");
        log.Should().NotBeNull("the administrator's read is logged");
        log!.Attribute("UserId").Should().Be(admin.ToString());
        log.Attribute("TargetUserId").Should().Be(other.ToString());
        log.Resource.Should().Contain("service.name", TelemetrySetup.ServiceName);
        log.Resource.Should().Contain(TelemetrySetup.EnvironmentAttribute, "Test");
        log.Describe().Should().NotContain(otherEmail, "the address is not logged");
    }
}

public class NoLogsEndpointTests : IClassFixture<NoLogsEndpointMcpServerFactory>
{
    private readonly NoLogsEndpointMcpServerFactory _factory;

    public NoLogsEndpointTests(NoLogsEndpointMcpServerFactory factory) => _factory = factory;

    [Fact]
    public async Task WithoutALogsEndpoint_NoLogIsSent()
    {
        var (admin, _) = await _factory.AddUserAsync(UserRole.Admin);
        var (_, otherEmail) = await _factory.AddUserAsync();
        using var client = _factory.CreateClient();

        var answer = await ToolCalls.CallAsync(client, McpServerFactory.Token(admin), "get_user_flashcards", new { email = otherEmail });
        answer.IsError.Should().BeFalse(answer.Text);

        _factory.Logs.Snapshot().Should().BeEmpty("no logging provider sends anything");
    }
}

public class ProductionLoggingTests : IClassFixture<ProductionLoggingMcpServerFactory>
{
    private readonly ProductionLoggingMcpServerFactory _factory;

    public ProductionLoggingTests(ProductionLoggingMcpServerFactory factory) => _factory = factory;

    [Fact]
    public async Task InProductionWithALogsEndpoint_LogsAreSentButNoTraces()
    {
        using var client = _factory.CreateClient();
        await client.GetAsync("/metrics");

        var log = await LogCapture.WaitForAsync(_factory.Logs, l => l.Category.StartsWith("Fiszki", StringComparison.Ordinal));
        log.Should().NotBeNull("the server's own startup logs are sent from the production environment");
        log!.Resource.Should().Contain(TelemetrySetup.EnvironmentAttribute, "Production");
        _factory.Services.GetService<TracerProvider>().Should().BeNull("traces stay off outside Development and Test");
    }
}

/// <summary>
/// Spec observability, "No credentials or user content in logs" (scenario "MCP request with an access token") and
/// "How users are identified in logs" (change add-log-export, task 4.2).
/// </summary>
public class LogPrivacyTests : IClassFixture<LoggingMcpServerFactory>
{
    private readonly LoggingMcpServerFactory _factory;
    private readonly Xunit.Abstractions.ITestOutputHelper _output;

    public LogPrivacyTests(LoggingMcpServerFactory factory, Xunit.Abstractions.ITestOutputHelper output)
    {
        _factory = factory;
        _output = output;
    }

    [Fact]
    public async Task NeitherTheTokenNorAFullAddress_ReachesTheExportedLogs()
    {
        var (admin, _) = await _factory.AddUserAsync(UserRole.Admin);
        var (regular, regularEmail) = await _factory.AddUserAsync();
        var (_, targetEmail) = await _factory.AddUserAsync();
        var adminToken = McpServerFactory.Token(admin);
        var regularToken = McpServerFactory.Token(regular);
        var expiredToken = McpServerFactory.Token(regular, expires: DateTime.UtcNow.AddMinutes(-30));
        var missingScopeToken = McpServerFactory.Token(regular, scope: "leaderboard:read");
        using var client = _factory.CreateClient();

        await ToolCalls.CallAsync(client, adminToken, "get_user_flashcards", new { email = targetEmail });
        await ToolCalls.CallAsync(client, regularToken, "get_user_flashcards", new { email = targetEmail });
        await ToolCalls.CallAsync(client, regularToken, "get_user_flashcards", new { email = "nobody-" + Guid.NewGuid().ToString("N") + "@example.com" });
        await ToolCalls.CallAsync(client, regularToken, "get_leaderboard", new { });
        await McpHttp.PostAsync(client, expiredToken, "tools/list");
        await McpHttp.PostAsync(client, missingScopeToken, "tools/call", new { name = "get_user_flashcards", arguments = new { email = targetEmail } });

        var logs = _factory.Logs.Snapshot();
        logs.Should().Contain(l => l.EventName == "AdministratorReadUserFlashcards" && l.Attribute("UserId") == admin.ToString(),
            "the flows reach the exporter");
        // What JwtBearer, ASP.NET Core and the MCP SDK write while these requests fail (change add-log-export, task 4.3).
        var libraryLogs = logs.Where(l => !l.Category.StartsWith("Fiszki", StringComparison.Ordinal)).ToList();
        foreach (var log in libraryLogs)
        {
            _output.WriteLine($"{log.Level} {log.Category} [{log.EventName}]: {log.Message}");
        }
        libraryLogs.Where(l => l.Category != "Microsoft.Hosting.Lifetime")
            .Should().OnlyContain(l => l.Level >= LogLevel.Warning, "library logs are sent from Warning up");
        var exported = logs.Select(l => l.Describe()).ToList();
        foreach (var value in new[] { adminToken, regularToken, expiredToken, missingScopeToken, targetEmail, regularEmail })
        {
            exported.Should().NotContain(text => text.Contains(value, StringComparison.Ordinal),
                "no log may contain an access token or a full email address");
        }
        // A token's signature alone is enough to recognise it.
        foreach (var token in new[] { adminToken, regularToken, expiredToken, missingScopeToken })
        {
            var signature = token[(token.LastIndexOf('.') + 1)..];
            exported.Should().NotContain(text => text.Contains(signature, StringComparison.Ordinal));
        }
    }
}

/// <summary>Spec observability, "MCP requests are logged" (change add-application-logging, task 6.2).</summary>
public class McpRequestLoggingTests : IClassFixture<LoggingMcpServerFactory>
{
    private readonly LoggingMcpServerFactory _factory;

    public McpRequestLoggingTests(LoggingMcpServerFactory factory) => _factory = factory;

    [Fact]
    public async Task AToolCall_IsLoggedWithToolAccountClientAndDuration()
    {
        var (userId, _) = await _factory.AddUserAsync();
        using var client = _factory.CreateClient();

        var answer = await ToolCalls.CallAsync(client, McpServerFactory.Token(userId), "get_leaderboard", new { });
        answer.IsError.Should().BeFalse(answer.Text);

        var log = await LogCapture.WaitForAsync(_factory.Logs, l => l.EventName == "McpToolCalled" && l.Attribute("UserId") == userId.ToString());
        log.Should().NotBeNull();
        log!.Level.Should().Be(LogLevel.Information);
        log.Attribute("ToolName").Should().Be("get_leaderboard");
        log.Attribute("ElapsedMs").Should().NotBeNull();
    }

    [Fact]
    public async Task AMissingScope_IsAWarningWithToolAndScope_WithoutTheToken()
    {
        var (userId, _) = await _factory.AddUserAsync();
        var token = McpServerFactory.Token(userId, scope: "leaderboard:read");
        using var client = _factory.CreateClient();

        await McpHttp.PostAsync(client, token, "tools/call", new { name = "get_user_flashcards", arguments = new { } });

        var log = await LogCapture.WaitForAsync(_factory.Logs, l => l.EventName == "McpScopeMissing" && l.Attribute("UserId") == userId.ToString());
        log.Should().NotBeNull();
        log!.Level.Should().Be(LogLevel.Warning);
        log.Attribute("ToolName").Should().Be("get_user_flashcards");
        log.Attribute("RequiredScope").Should().Be("flashcards:read");
        _factory.Logs.Snapshot().Select(l => l.Describe()).Should().NotContain(text => text.Contains(token));
    }

    [Fact]
    public async Task AnExpiredToken_IsRejectedWithItsReason_WithoutTheToken()
    {
        var (userId, _) = await _factory.AddUserAsync();
        var token = McpServerFactory.Token(userId, expires: DateTime.UtcNow.AddMinutes(-30));
        using var client = _factory.CreateClient();

        await McpHttp.PostAsync(client, token, "tools/list");

        var log = await LogCapture.WaitForAsync(_factory.Logs, l => l.EventName == "McpTokenRejected"
                                                                && l.Attribute("Reason") == "SecurityTokenExpiredException");
        log.Should().NotBeNull("an expired token is rejected and the exception type says why");
        log!.Level.Should().Be(LogLevel.Warning);
        _factory.Logs.Snapshot().Select(l => l.Describe()).Should().NotContain(text => text.Contains(token));
    }

    [Fact]
    public async Task ARefusedLookup_IsAWarningWithTheReasonAndMaskedEmail()
    {
        var (me, _) = await _factory.AddUserAsync();
        var (_, otherEmail) = await _factory.AddUserAsync();
        using var client = _factory.CreateClient();

        await ToolCalls.CallAsync(client, McpServerFactory.Token(me), "get_user_flashcards", new { email = otherEmail });

        var log = await LogCapture.WaitForAsync(_factory.Logs, l => l.EventName == "UserFlashcardsLookupRefused" && l.Attribute("UserId") == me.ToString());
        log.Should().NotBeNull();
        log!.Level.Should().Be(LogLevel.Warning);
        log.Attribute("Reason").Should().Be("NotAllowed");
        log.Attribute("MaskedEmail").Should().EndWith("***@example.com");
        _factory.Logs.Snapshot().Select(l => l.Describe()).Should().NotContain(text => text.Contains(otherEmail));
    }
}
