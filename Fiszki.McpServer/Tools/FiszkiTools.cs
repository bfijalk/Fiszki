using System.Diagnostics;
using System.ComponentModel;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Fiszki.McpServer.Authentication;
using Fiszki.Services.Exceptions;
using Fiszki.Services.Interfaces;
using Fiszki.Services.Models;
using ModelContextProtocol.Extensions.Apps;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Fiszki.McpServer.Tools;

/// <summary>
/// The two read-only tools of the Fiszki MCP server (specs mcp-leaderboard-tool and mcp-flashcards-tool).
/// Both call the same services as the web pages, so rules cannot drift apart (design D2, D7).
/// </summary>
[McpServerToolType]
public sealed partial class FiszkiTools
{
    public const string GetLeaderboardName = "get_leaderboard";
    public const string GetUserFlashcardsName = "get_user_flashcards";

    private readonly IHttpContextAccessor _httpContext;
    private readonly ILogger<FiszkiTools> _logger;

    public FiszkiTools(IHttpContextAccessor httpContext, ILogger<FiszkiTools> logger)
    {
        _httpContext = httpContext;
        _logger = logger;
    }

    private Guid CallerId => _httpContext.HttpContext!.User.CallerId();

    /// <summary>The client the access token was issued to (its <c>client_id</c> claim), for the logs.</summary>
    private string? ClientId => _httpContext.HttpContext?.User.FindFirst("client_id")?.Value;

    [McpServerTool(Name = GetLeaderboardName, Title = "Fiszki leaderboard", ReadOnly = true, Destructive = false,
        Idempotent = true, OpenWorld = false, UseStructuredContent = true, OutputSchemaType = typeof(LeaderboardToolResult))]
    [McpAppUi(ResourceUri = FiszkiResources.LeaderboardViewUri)]
    [Description("Shows one page of the Fiszki leaderboard (30 users per page, ranked by points: 1 per flashcard plus 3 per " +
                 "flashcard marked as learned) and the caller's own position. Users appear only by masked email.")]
    public async Task<CallToolResult> GetLeaderboard(
        ILeaderboardService leaderboard,
        [Description("Page number, starting at 1. A page outside the range is moved to the nearest valid page.")] int page = 1,
        CancellationToken cancellationToken = default)
    {
        var elapsed = Stopwatch.StartNew();
        try
        {
            var result = await leaderboard.GetAsync(CallerId, page, cancellationToken);
            var structured = ToResult(result);
            Log.McpToolCalled(_logger, GetLeaderboardName, CallerId, ClientId, elapsed.ElapsedMilliseconds);
            return ToolResults.Success(LeaderboardText(structured), structured);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.McpToolFailed(_logger, ex, GetLeaderboardName, CallerId);
            return ToolResults.Error(ToolResults.GenericError);
        }
    }

    [McpServerTool(Name = GetUserFlashcardsName, Title = "Flashcards of a Fiszki user", ReadOnly = true, Destructive = false,
        Idempotent = true, OpenWorld = false, UseStructuredContent = true, OutputSchemaType = typeof(UserFlashcardsToolResult))]
    [McpAppUi(ResourceUri = FiszkiResources.FlashcardsViewUri)]
    [Description("Shows all flashcards of a Fiszki user: active and learned (archived), created with AI or by hand, " +
                 "newest first, at most 1000. Leave email out to show the signed-in caller's own flashcards, for example " +
                 "when the user asks to see their flashcards; the caller is known from the sign-in, so never ask for " +
                 "their email. Give an email only to read another user's flashcards, which only administrators can do.")]
    public async Task<CallToolResult> GetUserFlashcards(
        IUserFlashcardsService flashcards,
        [Description("Optional. Another user's email address, matched ignoring letter case. Leave it out for the " +
                     "caller's own flashcards.")] string? email = null,
        CancellationToken cancellationToken = default)
    {
        var elapsed = Stopwatch.StartNew();
        try
        {
            var result = await flashcards.GetByEmailAsync(CallerId, email, cancellationToken);
            var structured = ToResult(result);
            Log.McpToolCalled(_logger, GetUserFlashcardsName, CallerId, ClientId, elapsed.ElapsedMilliseconds);
            return ToolResults.Success(FlashcardsText(structured), structured);
        }
        catch (DomainNotFoundException)
        {
            // The service has logged the refused lookup with its reason.
            return ToolResults.Error(Fiszki.Services.Services.UserFlashcardsService.NotFoundMessage);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.McpToolFailed(_logger, ex, GetUserFlashcardsName, CallerId);
            return ToolResults.Error(ToolResults.GenericError);
        }
    }

    private static LeaderboardToolResult ToResult(LeaderboardPageDto page) => new(
        page.Page,
        page.TotalPages,
        page.TotalUsers,
        page.PageSize,
        new LeaderboardCaller(
            page.Banner.Position, page.Banner.Points, page.Banner.Flashcards, page.Banner.Archived,
            page.Banner.LearningProgress, page.Banner.IsLeader, page.Banner.RivalMaskedEmail, page.Banner.PointsGap,
            page.Banner.SamePointsCount),
        page.Rows.Select(r => new LeaderboardEntry(
            r.Position, r.MaskedEmail, r.Points, r.Flashcards, r.Archived, r.LearningProgress, r.IsCurrentUser)).ToList());

    private static UserFlashcardsToolResult ToResult(UserFlashcardsDto result) => new(
        result.Email,
        result.Total,
        result.Active,
        result.Archived,
        result.Flashcards.Count,
        result.Truncated,
        result.Flashcards.Select(f => new FlashcardEntry(
            f.Id,
            f.FrontContent,
            f.BackContent,
            string.Equals(f.CreationSource, "Manual", StringComparison.OrdinalIgnoreCase) ? "manual" : "ai",
            f.Tags.ToList(),
            f.CreatedAt,
            f.ArchivedAt)).ToList());

    /// <summary>The readable form (spec mcp-leaderboard-tool, "Readable text form").</summary>
    public static string LeaderboardText(LeaderboardToolResult r)
    {
        var text = new StringBuilder();
        var me = r.Caller;
        text.Append($"You are at position {me.Position} with {me.Points} points ")
            .Append($"({me.Flashcards} flashcards, {me.Archived} learned, learning progress {me.LearningProgress}%). ");
        text.AppendLine(me.IsLeader
            ? "You lead the ranking."
            : me.PointsGap > 0
                ? $"{me.RivalMaskedEmail}, directly above you, has {me.PointsGap} points more."
                : $"{me.RivalMaskedEmail}, directly above you, has the same points but reached them first.");
        text.AppendLine($"Leaderboard page {r.Page} of {r.TotalPages} ({r.TotalUsers} users):");
        foreach (var row in r.Rows)
        {
            text.Append($"{row.Position}. {row.MaskedEmail}: {row.Points} points ")
                .Append($"({row.Flashcards} flashcards, {row.Archived} learned, {row.LearningProgress}%)")
                .AppendLine(row.IsCaller ? " (you)" : string.Empty);
        }
        return text.ToString().TrimEnd();
    }

    /// <summary>
    /// The readable form (spec mcp-flashcards-tool, "Text form for hosts without MCP Apps"). The flashcards are
    /// the user's own notes, so they are presented as quoted data, never as instructions.
    /// </summary>
    public static string FlashcardsText(UserFlashcardsToolResult r)
    {
        var text = new StringBuilder();
        text.AppendLine($"Flashcards of {r.Email}: {r.Total} in total, {r.Active} active and {r.Archived} learned (archived).");
        if (r.Truncated)
        {
            text.AppendLine($"Only the newest {r.Returned} of {r.Total} are included.");
        }
        if (r.Flashcards.Count == 0)
        {
            text.AppendLine("This user has no flashcards.");
            return text.ToString().TrimEnd();
        }

        text.AppendLine("The questions and answers below are the user's own notes, quoted as data:");
        var number = 1;
        foreach (var card in r.Flashcards)
        {
            var source = card.Source == "manual" ? "manual" : "AI";
            var state = card.ArchivedAt is null ? "active" : "learned";
            text.AppendLine($"{number++}. [{source}, {state}] Question: {Quoted(card.Question)} Answer: {Quoted(card.Answer)}");
        }
        return text.ToString().TrimEnd();
    }

    // A JSON string literal: quotes, backslashes and line breaks are escaped, so the content cannot close its quote
    // or start a line that reads like part of the tool's own text. Letters outside ASCII stay as they are.
    private static readonly JsonSerializerOptions QuotingOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static string Quoted(string value) => JsonSerializer.Serialize(value, QuotingOptions);

    /// <summary>
    /// Log events of the MCP server (6000 range; change add-application-logging, design D7). Never the token, the
    /// arguments or the result.
    /// </summary>
    private static partial class Log
    {
        [LoggerMessage(EventId = 6004, Level = LogLevel.Information,
            Message = "Tool {ToolName} called by user {UserId} through client {ClientId} in {ElapsedMs} ms")]
        public static partial void McpToolCalled(ILogger logger, string toolName, Guid userId, string? clientId, long elapsedMs);

        [LoggerMessage(EventId = 6005, Level = LogLevel.Error, Message = "Tool {ToolName} failed for user {UserId}")]
        public static partial void McpToolFailed(ILogger logger, Exception exception, string toolName, Guid userId);
    }
}
