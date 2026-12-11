using System.Text.Json;

namespace Fiszki.McpServer.Tests;

/// <summary>
/// Checks a tool's structured content against its declared output schema the way hosts do (spec mcp-server,
/// "Structured content matches the output schema"; design D7): required properties present and every value
/// of the declared type, recursively through objects and arrays. It covers the keywords the tools' generated
/// schemas use (type, properties, required, items); formats are not checked.
/// </summary>
public static class OutputSchema
{
    /// <summary>The problems found, as JSON paths with a reason; empty when the content matches.</summary>
    public static IReadOnlyList<string> Problems(JsonElement schema, JsonElement value)
    {
        var problems = new List<string>();
        Check(schema, value, "data", problems);
        return problems;
    }

    private static void Check(JsonElement schema, JsonElement value, string path, List<string> problems)
    {
        if (schema.TryGetProperty("type", out var type) && !Allows(type, value))
        {
            problems.Add($"{path} must be of type {type}, but is {value.ValueKind}");
            return;
        }

        if (value.ValueKind == JsonValueKind.Object)
        {
            if (schema.TryGetProperty("required", out var required))
            {
                foreach (var name in required.EnumerateArray().Select(r => r.GetString()!))
                {
                    if (!value.TryGetProperty(name, out _)) problems.Add($"{path} must have required property '{name}'");
                }
            }
            if (schema.TryGetProperty("properties", out var properties))
            {
                foreach (var property in properties.EnumerateObject())
                {
                    if (value.TryGetProperty(property.Name, out var child)) Check(property.Value, child, $"{path}/{property.Name}", problems);
                }
            }
        }
        else if (value.ValueKind == JsonValueKind.Array && schema.TryGetProperty("items", out var items))
        {
            var index = 0;
            foreach (var item in value.EnumerateArray()) Check(items, item, $"{path}/{index++}", problems);
        }
    }

    private static bool Allows(JsonElement type, JsonElement value) => type.ValueKind == JsonValueKind.Array
        ? type.EnumerateArray().Any(t => Is(t.GetString(), value))
        : Is(type.GetString(), value);

    private static bool Is(string? type, JsonElement value) => type switch
    {
        "object" => value.ValueKind == JsonValueKind.Object,
        "array" => value.ValueKind == JsonValueKind.Array,
        "string" => value.ValueKind == JsonValueKind.String,
        "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
        "number" => value.ValueKind == JsonValueKind.Number,
        "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "null" => value.ValueKind == JsonValueKind.Null,
        _ => true,
    };
}
