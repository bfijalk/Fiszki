using System.Net;
using FluentAssertions;
using ModelContextProtocol.Extensions.Apps;
using Xunit;

namespace Fiszki.McpServer.Tests;

/// <summary>
/// Spec mcp-flashcards-tool: "Flashcard view in MCP Apps hosts" and "Flashcard content is shown as text"
/// (task 6.1). How hosts render the view is checked by hand in task 7.3.
/// </summary>
public class ViewTests : IClassFixture<McpServerFactory>
{
    private const string ViewUri = "ui://fiszki/flashcards.html";
    private readonly McpServerFactory _factory;

    public ViewTests(McpServerFactory factory) => _factory = factory;

    [Fact]
    public async Task FlashcardsTool_PointsAtTheView_AndTheLeaderboardToolDoesNot()
    {
        var (me, _) = await _factory.AddUserAsync();
        using var client = _factory.CreateClient();

        var response = await McpHttp.PostAsync(client, McpServerFactory.Token(me), "tools/list");

        var tools = (await McpHttp.MessageAsync(response)).GetProperty("result").GetProperty("tools").EnumerateArray().ToList();
        var flashcards = tools.Single(t => t.GetProperty("name").GetString() == "get_user_flashcards");
        flashcards.GetProperty("_meta").GetProperty("ui").GetProperty("resourceUri").GetString().Should().Be(ViewUri);
        var leaderboard = tools.Single(t => t.GetProperty("name").GetString() == "get_leaderboard");
        leaderboard.TryGetProperty("_meta", out var meta).Should().Be(false, meta.ToString());
    }

    [Fact]
    public async Task View_IsServedWithTheMcpAppsMimeType()
    {
        var (me, _) = await _factory.AddUserAsync();
        using var client = _factory.CreateClient();

        var response = await McpHttp.PostAsync(client, McpServerFactory.Token(me), "resources/read", new { uri = ViewUri });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var content = (await McpHttp.MessageAsync(response)).GetProperty("result").GetProperty("contents")[0];
        content.GetProperty("uri").GetString().Should().Be(ViewUri);
        content.GetProperty("mimeType").GetString().Should().Be(McpApps.HtmlMimeType);
        content.GetProperty("text").GetString().Should().StartWith("<!DOCTYPE html>");
    }

    [Fact]
    public async Task View_LoadsNothingFromOutside_AndNeverParsesContentAsMarkup()
    {
        var (me, _) = await _factory.AddUserAsync();
        using var client = _factory.CreateClient();

        var response = await McpHttp.PostAsync(client, McpServerFactory.Token(me), "resources/read", new { uri = ViewUri });
        var html = (await McpHttp.MessageAsync(response)).GetProperty("result").GetProperty("contents")[0].GetProperty("text").GetString()!;

        html.Should().NotContain("http://").And.NotContain("https://");
        html.Should().NotContain("innerHTML").And.NotContain("outerHTML").And.NotContain("insertAdjacentHTML").And.NotContain("document.write");
        html.Should().Contain("ui/initialize").And.Contain("ui/notifications/initialized").And.Contain("ui/notifications/tool-result");
    }

    [Fact]
    public async Task View_NeedsAValidTokenLikeEverythingElse()
    {
        using var client = _factory.CreateClient();

        var response = await McpHttp.PostAsync(client, token: null, "resources/read", new { uri = ViewUri });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
