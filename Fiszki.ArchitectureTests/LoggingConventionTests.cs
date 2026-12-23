using System.Reflection;
using Microsoft.Extensions.Logging;
using Xunit;
using static Fiszki.ArchitectureTests.FiszkiArchitecture;

namespace Fiszki.ArchitectureTests;

/// <summary>
/// Every log event Fiszki writes itself is a source-generated <c>[LoggerMessage]</c> method with an event id and an
/// event name that are unique across the website, the services and the MCP server, and an id inside the ranges of
/// the convention (change add-log-export, design D5; spec observability, "Log events have stable names").
/// </summary>
public class LoggingConventionTests
{
    private const int LowestEventId = 1000;
    private const int HighestEventId = 7999;

    private static readonly Assembly[] FiszkiAssemblies = [ServicesAssembly, WebAssembly, McpServerAssembly];

    internal sealed record LogEvent(string Method, int Id, string Name);

    internal static IReadOnlyList<LogEvent> AllLogEvents() =>
        FiszkiAssemblies
            .SelectMany(assembly => assembly.GetTypes())
            .SelectMany(type => type.GetMethods(
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance |
                BindingFlags.DeclaredOnly))
            .Select(method => (method, attribute: method.GetCustomAttribute<LoggerMessageAttribute>()))
            .Where(m => m.attribute is not null)
            .Select(m => new LogEvent(
                $"{m.method.DeclaringType!.FullName}.{m.method.Name}",
                m.attribute!.EventId,
                // The generator names the event after the method when the attribute does not.
                m.attribute.EventName ?? m.method.Name))
            .ToList();

    [Fact]
    public void Log_events_are_found()
    {
        // Guards the reflection itself: the attribute stays in the assemblies' metadata, so the checks below see the
        // events. ClientMetadataDocumentRefused (5010) is the first event of the convention.
        Assert.Contains(AllLogEvents(), e => e.Name == "ClientMetadataDocumentRefused" && e.Id == 5010);
    }

    [Fact]
    public void Log_event_ids_lie_in_the_ranges_of_the_convention()
    {
        var outOfRange = AllLogEvents()
            .Where(e => e.Id is < LowestEventId or > HighestEventId)
            .Select(e => $"{e.Method}: {e.Id}")
            .ToList();

        Assert.True(outOfRange.Count == 0,
            $"Event ids must lie in {LowestEventId}-{HighestEventId}: {string.Join(", ", outOfRange)}");
    }

    [Fact]
    public void Log_event_ids_are_unique()
    {
        var duplicates = AllLogEvents()
            .GroupBy(e => e.Id)
            .Where(g => g.Count() > 1)
            .Select(g => $"{g.Key}: {string.Join(", ", g.Select(e => e.Method))}")
            .ToList();

        Assert.True(duplicates.Count == 0, $"Event ids used more than once: {string.Join("; ", duplicates)}");
    }

    [Fact]
    public void Log_event_names_are_unique()
    {
        var duplicates = AllLogEvents()
            .GroupBy(e => e.Name, StringComparer.Ordinal)
            .Where(g => g.Count() > 1)
            .Select(g => $"{g.Key}: {string.Join(", ", g.Select(e => e.Method))}")
            .ToList();

        Assert.True(duplicates.Count == 0, $"Event names used more than once: {string.Join("; ", duplicates)}");
    }
}
