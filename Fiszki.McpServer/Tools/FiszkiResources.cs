using System.ComponentModel;
using ModelContextProtocol.Server;

namespace Fiszki.McpServer.Tools;

/// <summary>
/// The MCP App view of get_user_flashcards (spec mcp-flashcards-tool, "Flashcard view in MCP Apps hosts";
/// design D8): one self-contained HTML page, embedded in the assembly.
/// </summary>
[McpServerResourceType]
public sealed class FiszkiResources
{
    public const string FlashcardsViewUri = "ui://fiszki/flashcards.html";

    /// <summary>The MCP Apps HTML profile (the value of McpApps.HtmlMimeType, which is not a constant).</summary>
    public const string AppHtmlMimeType = "text/html;profile=mcp-app";

    private static readonly Lazy<string> Html = new(() =>
    {
        using var stream = typeof(FiszkiResources).Assembly.GetManifestResourceStream("Fiszki.McpServer.ui.flashcards.html")
            ?? throw new InvalidOperationException("The embedded flashcards view is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    });

    [McpServerResource(UriTemplate = FlashcardsViewUri, Name = "flashcards-view", Title = "Fiszki flashcards", MimeType = AppHtmlMimeType)]
    [Description("Shows a Fiszki user's flashcards as cards that flip between question and answer.")]
    public static string FlashcardsView() => Html.Value;
}
