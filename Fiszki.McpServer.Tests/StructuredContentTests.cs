using System.Text.Json;
using FluentAssertions;
using Fiszki.Database.Entities;
using Xunit;

namespace Fiszki.McpServer.Tests;

/// <summary>Spec mcp-server, "Structured content matches the output schema" (task 8.1).</summary>
public class StructuredContentTests : IClassFixture<McpServerFactory>
{
    private readonly McpServerFactory _factory;

    public StructuredContentTests(McpServerFactory factory) => _factory = factory;

    private async Task<ToolAnswer> CallAsync(Guid caller, string tool, object arguments)
    {
        using var client = _factory.CreateClient();
        return await ToolCalls.CallAsync(client, McpServerFactory.Token(caller), tool, arguments);
    }

    private async Task<JsonElement> OutputSchemaAsync(Guid caller, string tool)
    {
        using var client = _factory.CreateClient();
        var response = await McpHttp.PostAsync(client, McpServerFactory.Token(caller), "tools/list");
        var tools = (await McpHttp.MessageAsync(response)).GetProperty("result").GetProperty("tools").EnumerateArray();
        return tools.Single(t => t.GetProperty("name").GetString() == tool).GetProperty("outputSchema").Clone();
    }

    [Fact]
    public async Task Leaderboard_ForTheLeader_SendsNullForTheUserAbove_AndMatchesTheOutputSchema()
    {
        var (leader, _) = await _factory.AddUserAsync();
        var top = (await CallAsync(leader, "get_leaderboard", new { })).Structured.GetProperty("rows")[0].GetProperty("points").GetInt32();
        // A learned flashcard is worth 4 points (1 + 3), so this puts the caller strictly ahead of everyone.
        await ToolCalls.AddFlashcardsAsync(_factory, leader, top / 4 + 1, i => ($"card {i}", CreationSource.Ai, true, i));

        var answer = await CallAsync(leader, "get_leaderboard", new { });

        answer.IsError.Should().BeFalse(answer.Text);
        var caller = answer.Structured.GetProperty("caller");
        caller.GetProperty("isLeader").GetBoolean().Should().BeTrue();
        caller.GetProperty("rivalMaskedEmail").ValueKind.Should().Be(JsonValueKind.Null);
        caller.GetProperty("pointsGap").ValueKind.Should().Be(JsonValueKind.Null);
        OutputSchema.Problems(await OutputSchemaAsync(leader, "get_leaderboard"), answer.Structured).Should().BeEmpty();
    }

    [Fact]
    public async Task Flashcards_SendNullAsTheArchivingDateOfActiveCards_AndMatchTheOutputSchema()
    {
        var (me, email) = await _factory.AddUserAsync();
        await ToolCalls.AddFlashcardsAsync(_factory, me, 4, i => ($"card {i}", i % 2 == 0 ? CreationSource.Ai : CreationSource.Manual, i < 2, i));

        var answer = await CallAsync(me, "get_user_flashcards", new { email });

        answer.IsError.Should().BeFalse(answer.Text);
        var cards = answer.Structured.GetProperty("flashcards").EnumerateArray().ToList();
        cards.Should().HaveCount(4);
        cards.Count(c => c.GetProperty("archivedAt").ValueKind == JsonValueKind.Null).Should().Be(2);
        cards.Count(c => c.GetProperty("archivedAt").ValueKind == JsonValueKind.String).Should().Be(2);
        OutputSchema.Problems(await OutputSchemaAsync(me, "get_user_flashcards"), answer.Structured).Should().BeEmpty();
    }

    [Fact]
    public async Task TheCheck_FindsAPropertyThatIsLeftOut()
    {
        var (me, _) = await _factory.AddUserAsync();
        var schema = await OutputSchemaAsync(me, "get_user_flashcards");
        var withoutArchivedAt = JsonDocument.Parse(
            """{"email":"a@b.c","total":1,"active":1,"archived":0,"returned":1,"truncated":false,"flashcards":[""" +
            """{"id":"5f0c8a4e-1f7a-4b8e-9a51-2f3c4d5e6f70","question":"q","answer":"a","source":"ai","tags":[],"createdAt":"2026-12-11T10:00:00Z"}]}""").RootElement;

        OutputSchema.Problems(schema, withoutArchivedAt).Should().Equal("data/flashcards/0 must have required property 'archivedAt'");
    }
}
