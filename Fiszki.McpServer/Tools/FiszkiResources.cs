using System.ComponentModel;
using ModelContextProtocol.Server;

namespace Fiszki.McpServer.Tools;

/// <summary>
/// The MCP App views of the tools, one self-contained HTML page per tool, embedded in the assembly (spec
/// mcp-server, "Every tool has a view"; design D8 and D11).
/// </summary>
[McpServerResourceType]
public sealed class FiszkiResources
{
    public const string FlashcardsViewUri = "ui://fiszki/flashcards.html";
    public const string LeaderboardViewUri = "ui://fiszki/leaderboard.html";

    /// <summary>The MCP Apps HTML profile (the value of McpApps.HtmlMimeType, which is not a constant).</summary>
    public const string AppHtmlMimeType = "text/html;profile=mcp-app";

    private static readonly Lazy<string> FlashcardsHtml = new(() => Load("flashcards.html"));
    private static readonly Lazy<string> LeaderboardHtml = new(() => Load("leaderboard.html"));

    [McpServerResource(UriTemplate = FlashcardsViewUri, Name = "flashcards-view", Title = "Fiszki flashcards", MimeType = AppHtmlMimeType)]
    [Description("Shows a Fiszki user's flashcards as cards that flip between question and answer.")]
    public static string FlashcardsView() => FlashcardsHtml.Value;

    [McpServerResource(UriTemplate = LeaderboardViewUri, Name = "leaderboard-view", Title = "Fiszki leaderboard", MimeType = AppHtmlMimeType)]
    [Description("Shows the caller's place in the Fiszki leaderboard above a table of one page of the ranking.")]
    public static string LeaderboardView() => LeaderboardHtml.Value;

    private static string Load(string fileName)
    {
        using var stream = typeof(FiszkiResources).Assembly.GetManifestResourceStream("Fiszki.McpServer.ui." + fileName)
            ?? throw new InvalidOperationException($"The embedded view {fileName} is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
