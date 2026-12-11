using System.Net;
using System.Text.Json;
using FluentAssertions;
using Fiszki.Database.Entities;
using Xunit;

// The in-memory database is shared by every test server in this process, and the leaderboard depends on
// all users in it, so test classes run one after another.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Fiszki.McpServer.Tests;

/// <summary>A tools/call answer: the text block, the structured content and the error flag.</summary>
public sealed record ToolAnswer(string Text, JsonElement Structured, bool IsError);

public static class ToolCalls
{
    public static async Task<ToolAnswer> CallAsync(HttpClient client, string token, string tool, object arguments)
    {
        var response = await McpHttp.PostAsync(client, token, "tools/call", new { name = tool, arguments });
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var result = (await McpHttp.MessageAsync(response)).GetProperty("result");
        var text = result.GetProperty("content")[0].GetProperty("text").GetString()!;
        var structured = result.TryGetProperty("structuredContent", out var s) ? s.Clone() : default;
        var isError = result.TryGetProperty("isError", out var e) && e.GetBoolean();
        return new ToolAnswer(text, structured, isError);
    }

    public static async Task AddFlashcardsAsync(McpServerFactory factory, Guid owner, int count, Func<int, (string Front, CreationSource Source, bool Archived, int MinutesAgo)>? shape = null)
    {
        var now = DateTime.UtcNow;
        await factory.WithDatabaseAsync(async db =>
        {
            for (var i = 0; i < count; i++)
            {
                var (front, source, archived, minutesAgo) = shape?.Invoke(i) ?? ($"card {i}", CreationSource.Ai, false, i);
                db.Flashcards.Add(new Flashcard
                {
                    Id = Guid.NewGuid(),
                    UserId = owner,
                    FrontContent = front,
                    BackContent = "answer to " + front,
                    CreationSource = source,
                    Tags = new List<string> { "t1" },
                    CreatedAt = now.AddMinutes(-minutesAgo),
                    UpdatedAt = now.AddMinutes(-minutesAgo),
                    ArchivedAt = archived ? now : null,
                });
            }
            await db.SaveChangesAsync();
        });
    }
}
