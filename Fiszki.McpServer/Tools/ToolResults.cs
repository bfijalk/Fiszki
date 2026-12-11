using System.Text.Json;
using System.Text.Json.Serialization;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;

namespace Fiszki.McpServer.Tools;

/// <summary>Structured output of get_leaderboard (spec mcp-leaderboard-tool, "Result content").</summary>
public sealed record LeaderboardToolResult(
    int Page,
    int TotalPages,
    int TotalUsers,
    int PageSize,
    LeaderboardCaller Caller,
    IReadOnlyList<LeaderboardEntry> Rows);

/// <summary>One leaderboard row; users appear only by their masked email.</summary>
public sealed record LeaderboardEntry(
    int Position,
    string MaskedEmail,
    int Points,
    int Flashcards,
    int Archived,
    int LearningProgress,
    bool IsCaller);

/// <summary>The caller's own place, whatever page is shown.</summary>
public sealed record LeaderboardCaller(
    int Position,
    int Points,
    int Flashcards,
    int Archived,
    int LearningProgress,
    bool IsLeader,
    string? RivalMaskedEmail,
    int? PointsGap,
    int SamePointsCount);

/// <summary>Structured output of get_user_flashcards (spec mcp-flashcards-tool), also what the view renders.</summary>
public sealed record UserFlashcardsToolResult(
    string Email,
    int Total,
    int Active,
    int Archived,
    int Returned,
    bool Truncated,
    IReadOnlyList<FlashcardEntry> Flashcards);

/// <summary>One flashcard. <see cref="Source"/> is "ai" or "manual".</summary>
public sealed record FlashcardEntry(
    Guid Id,
    string Question,
    string Answer,
    string Source,
    IReadOnlyList<string> Tags,
    DateTime CreatedAt,
    DateTime? ArchivedAt);

/// <summary>Builds tool results: a readable text block for every host and model, plus structured content.</summary>
public static class ToolResults
{
    /// <summary>The only message an unexpected failure shows (spec mcp-server, "Errors reveal no internals").</summary>
    public const string GenericError = "The request could not be completed. Please try again later.";

    // The SDK's options leave out null properties, but the output schema generated from the result records lists
    // every property as required, so a missing one fails hosts that check the schema. Nulls are sent (design D7).
    private static readonly JsonSerializerOptions StructuredOptions =
        new(McpJsonUtilities.DefaultOptions) { DefaultIgnoreCondition = JsonIgnoreCondition.Never };

    public static CallToolResult Success<T>(string text, T structured) => new()
    {
        Content = [new TextContentBlock { Text = text }],
        StructuredContent = JsonSerializer.SerializeToElement(structured, StructuredOptions),
    };

    public static CallToolResult Error(string message) => new()
    {
        Content = [new TextContentBlock { Text = message }],
        IsError = true,
    };
}
