using System.Diagnostics;
using Fiszki.Observability;
using Fiszki.Tests.Integration.OAuth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Trace;

namespace Fiszki.Tests.Integration.Observability;

/// <summary>
/// What the OTLP log exporter receives for one record, copied out of the <see cref="LogRecord"/>, which the SDK
/// reuses after the export call.
/// </summary>
public sealed record CapturedLog(
    string Category,
    LogLevel Level,
    int EventId,
    string? EventName,
    string? Message,
    string? Body,
    IReadOnlyDictionary<string, string?> Attributes,
    string? ExceptionType,
    string? ExceptionText,
    ActivityTraceId TraceId,
    ActivitySpanId SpanId,
    IReadOnlyDictionary<string, string?> Resource)
{
    public string? Attribute(string key) => Attributes.TryGetValue(key, out var value) ? value : null;

    /// <summary>Everything the record carries as text: message, body, attributes, exception and resource.</summary>
    public string Describe() =>
        string.Join('\n', new[] { Category, EventName, Message, Body, ExceptionType, ExceptionText }
            .Concat(Attributes.Select(a => $"{a.Key}={a.Value}"))
            .Concat(Resource.Select(a => $"{a.Key}={a.Value}"))
            .Where(text => text is not null));

    public static CapturedLog From(LogRecord record, IReadOnlyDictionary<string, string?> resource) => new(
        record.CategoryName ?? string.Empty,
#pragma warning disable CS0618 // LogLevel is the level the record was written at; Severity is derived from it.
        record.LogLevel,
#pragma warning restore CS0618
        record.EventId.Id,
        record.EventId.Name,
        record.FormattedMessage,
        record.Body,
        (record.Attributes ?? [])
            .GroupBy(a => a.Key)
            .ToDictionary(g => g.Key, g => g.Last().Value?.ToString()),
        record.Exception?.GetType().FullName,
        record.Exception?.ToString(),
        record.TraceId,
        record.SpanId,
        resource);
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
            into.Add(CapturedLog.From(record, resource));
        }
        return ExportResult.Success;
    }
}

/// <summary>
/// The website with a logs endpoint on a port nothing listens on, as when the stack is not running, and a capturing
/// exporter next to the OTLP one, so tests see each record the application sends (change add-log-export, design D8).
/// Client metadata documents come from memory (<see cref="OAuthWebApplicationFactory"/>).
/// </summary>
public class LoggingWebApplicationFactory : OAuthWebApplicationFactory
{
    /// <summary>Port 1 is not served: the OTLP export fails, as when the monitoring stack is not running.</summary>
    public const string UnusedOtlpLogsEndpoint = "http://127.0.0.1:1/otlp/v1/logs";

    private readonly string _environment;
    private readonly bool _logsEndpoint;
    private readonly bool _tracesEndpoint;

    public LoggingWebApplicationFactory(string environment, bool logsEndpoint, bool tracesEndpoint)
    {
        _environment = environment;
        _logsEndpoint = logsEndpoint;
        _tracesEndpoint = tracesEndpoint;
    }

    public LockedCollection<CapturedLog> Logs { get; } = new();

    /// <summary>Where the logs go instead of the unused port, for a test with a receiver of its own.</summary>
    public string? LogsEndpoint { get; init; }

    /// <summary>The headers setting, for a test that checks what reaches the destination.</summary>
    public string? LogsHeaders { get; init; }

    public LockedCollection<Activity> Spans { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseEnvironment(_environment);
        builder.UseSetting("TestMode", "true");
        if (_logsEndpoint)
        {
            builder.UseSetting(TelemetrySetup.OtlpLogsEndpointSetting, LogsEndpoint ?? UnusedOtlpLogsEndpoint);
        }
        if (LogsHeaders is not null)
        {
            builder.UseSetting(TelemetrySetup.OtlpLogsHeadersSetting, LogsHeaders);
        }
        if (_tracesEndpoint)
        {
            builder.UseSetting(TelemetrySetup.OtlpEndpointSetting, TracingWebApplicationFactory.UnusedOtlpEndpoint);
        }

        LogCaptureSetup.CaptureInto(builder, Logs);
        builder.ConfigureTestServices(services =>
            services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddInMemoryExporter(Spans)));
    }

    /// <summary>Waits briefly for a record, since some are written just after the response.</summary>
    public async Task<CapturedLog?> WaitForLogAsync(Func<CapturedLog, bool> match)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            var log = Logs.Snapshot().FirstOrDefault(match);
            if (log is not null)
            {
                return log;
            }
            await Task.Delay(50);
        }
        return null;
    }

    /// <summary>The address of a client metadata document that does not exist, so the resolver refuses it.</summary>
    public static string MissingClientId() => $"https://app.example.com/oauth/missing-{Guid.NewGuid():N}.json";
}

/// <summary>Adds the capturing exporter to any website factory.</summary>
public static class LogCaptureSetup
{
    /// <summary>
    /// Only takes effect when the application registers the logging provider: without a logs endpoint there is none,
    /// and nothing is captured. Synchronous, so a record is there as soon as it is written. Registered after the
    /// application's own processors, so it sees each record as the OTLP exporter does.
    /// </summary>
    public static void CaptureInto(IWebHostBuilder builder, LockedCollection<CapturedLog> logs) =>
        builder.ConfigureTestServices(services => services.ConfigureOpenTelemetryLoggerProvider(logging =>
            logging.AddProcessor(new SimpleLogRecordExportProcessor(new CapturingLogExporter(logs)))));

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

/// <summary>The Test environment with a logs endpoint, as a class fixture.</summary>
public sealed class TestLoggingWebApplicationFactory()
    : LoggingWebApplicationFactory("Test", logsEndpoint: true, tracesEndpoint: false);

/// <summary>The same with a traces endpoint too, for the link between a record and its request's trace.</summary>
public sealed class TracedLoggingWebApplicationFactory()
    : LoggingWebApplicationFactory("Test", logsEndpoint: true, tracesEndpoint: true);

/// <summary>
/// A minimal OTLP/HTTP receiver on a free local port: it keeps the request line, headers and body of each export and
/// answers 200, so a test can check what actually leaves the application.
/// </summary>
public sealed class OtlpLogReceiver : IAsyncDisposable
{
    private readonly System.Net.Sockets.TcpListener _listener = new(System.Net.IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _loop;

    public OtlpLogReceiver()
    {
        _listener.Start();
        _loop = Task.Run(AcceptAsync);
    }

    public string Endpoint => $"http://127.0.0.1:{((System.Net.IPEndPoint)_listener.LocalEndpoint).Port}/otlp/v1/logs";

    public LockedCollection<(string Head, byte[] Body)> Requests { get; } = new();

    public async Task<bool> WaitForAsync(Func<(string Head, byte[] Body), bool> match, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (Requests.Snapshot().Any(match))
            {
                return true;
            }
            await Task.Delay(100);
        }
        return false;
    }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            System.Net.Sockets.TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_stop.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            using (client)
            {
                var stream = client.GetStream();
                var buffer = new List<byte>();
                var chunk = new byte[8192];
                int headEnd;
                while ((headEnd = IndexOfHeadEnd(buffer)) < 0)
                {
                    var read = await stream.ReadAsync(chunk, _stop.Token);
                    if (read == 0) { break; }
                    buffer.AddRange(chunk[..read]);
                }
                if (headEnd < 0) { continue; }

                var head = System.Text.Encoding.ASCII.GetString(buffer.ToArray(), 0, headEnd);
                var lengthLine = head.Split("\r\n").FirstOrDefault(l => l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase));
                var length = lengthLine is null ? 0 : int.Parse(lengthLine.Split(':')[1].Trim());
                while (buffer.Count - (headEnd + 4) < length)
                {
                    var read = await stream.ReadAsync(chunk, _stop.Token);
                    if (read == 0) { break; }
                    buffer.AddRange(chunk[..read]);
                }

                Requests.Add((head, buffer.Skip(headEnd + 4).Take(length).ToArray()));
                await stream.WriteAsync("HTTP/1.1 200 OK\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray(), _stop.Token);
            }
        }
    }

    private static int IndexOfHeadEnd(List<byte> buffer)
    {
        for (var i = 0; i + 3 < buffer.Count; i++)
        {
            if (buffer[i] == '\r' && buffer[i + 1] == '\n' && buffer[i + 2] == '\r' && buffer[i + 3] == '\n')
            {
                return i;
            }
        }
        return -1;
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Stop();
        try { await _loop; } catch (OperationCanceledException) { }
        _stop.Dispose();
    }
}
