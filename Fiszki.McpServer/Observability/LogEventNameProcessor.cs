using OpenTelemetry;
using OpenTelemetry.Logs;

namespace Fiszki.McpServer.Observability;

/// <summary>
/// Copies a record's event name into the attribute <c>event.name</c> before export. The OTLP exporter sends the
/// event name only in the record's own event name field, which Loki 3 does not keep, so without this a search by
/// event name would find nothing (spec observability, "Log events have stable names"; change add-log-export, design
/// D3, found against live output). The MCP server and the website each have a copy (add-local-observability, D8).
/// </summary>
public sealed class LogEventNameProcessor : BaseProcessor<LogRecord>
{
    public const string EventNameAttribute = "event.name";

    public override void OnEnd(LogRecord data)
    {
        var name = data.EventId.Name;
        if (string.IsNullOrEmpty(name))
        {
            return;
        }

        var attributes = data.Attributes is null
            ? new List<KeyValuePair<string, object?>>(1)
            : new List<KeyValuePair<string, object?>>(data.Attributes);
        attributes.Add(new KeyValuePair<string, object?>(EventNameAttribute, name));
        data.Attributes = attributes;
    }
}
