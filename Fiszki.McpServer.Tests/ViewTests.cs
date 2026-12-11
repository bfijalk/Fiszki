using System.Net;
using FluentAssertions;
using ModelContextProtocol.Extensions.Apps;
using Xunit;

namespace Fiszki.McpServer.Tests;

/// <summary>
/// The MCP App views: spec mcp-server, "Every tool has a view", "Views are self-contained and show data as
/// text" and "Tool errors in a view"; spec mcp-flashcards-tool, "Flashcard view in MCP Apps hosts"; spec
/// mcp-leaderboard-tool, "Leaderboard view in MCP Apps hosts" (tasks 6.1, 8.2 and 8.3). How hosts render the
/// views is checked by hand in task 7.3.
/// </summary>
public class ViewTests : IClassFixture<McpServerFactory>
{
    private const string FlashcardsViewUri = "ui://fiszki/flashcards.html";
    private const string LeaderboardViewUri = "ui://fiszki/leaderboard.html";
    private readonly McpServerFactory _factory;

    public ViewTests(McpServerFactory factory) => _factory = factory;

    private async Task<List<System.Text.Json.JsonElement>> ToolsAsync(HttpClient client, Guid caller)
    {
        var response = await McpHttp.PostAsync(client, McpServerFactory.Token(caller), "tools/list");
        return (await McpHttp.MessageAsync(response)).GetProperty("result").GetProperty("tools").EnumerateArray().ToList();
    }

    [Theory]
    [InlineData("get_user_flashcards", FlashcardsViewUri)]
    [InlineData("get_leaderboard", LeaderboardViewUri)]
    public async Task EachTool_PointsAtItsOwnView(string tool, string viewUri)
    {
        var (me, _) = await _factory.AddUserAsync();
        using var client = _factory.CreateClient();

        var tools = await ToolsAsync(client, me);

        var entry = tools.Single(t => t.GetProperty("name").GetString() == tool);
        entry.GetProperty("_meta").GetProperty("ui").GetProperty("resourceUri").GetString().Should().Be(viewUri);
    }

    [Fact]
    public async Task EveryTool_HasAViewServedWithTheMcpAppsMimeType()
    {
        var (me, _) = await _factory.AddUserAsync();
        using var client = _factory.CreateClient();

        var tools = await ToolsAsync(client, me);

        tools.Should().NotBeEmpty();
        foreach (var tool in tools)
        {
            var name = tool.GetProperty("name").GetString();
            var hasView = tool.TryGetProperty("_meta", out var meta) && meta.TryGetProperty("ui", out var ui)
                && ui.TryGetProperty("resourceUri", out _);
            hasView.Should().BeTrue($"every tool needs a view, and {name} names none");
            var uri = meta.GetProperty("ui").GetProperty("resourceUri").GetString()!;
            uri.Should().StartWith("ui://fiszki/", $"the view of {name} is one of the server's own resources");

            var response = await McpHttp.PostAsync(client, McpServerFactory.Token(me), "resources/read", new { uri });

            response.StatusCode.Should().Be(HttpStatusCode.OK, $"the view of {name} is served");
            var content = (await McpHttp.MessageAsync(response)).GetProperty("result").GetProperty("contents")[0];
            content.GetProperty("mimeType").GetString().Should().Be(McpApps.HtmlMimeType, $"the view of {name} is an MCP App");
        }
    }

    [Theory]
    [InlineData(FlashcardsViewUri)]
    [InlineData(LeaderboardViewUri)]
    public async Task View_IsServedWithTheMcpAppsMimeType(string viewUri)
    {
        var (me, _) = await _factory.AddUserAsync();
        using var client = _factory.CreateClient();

        var response = await McpHttp.PostAsync(client, McpServerFactory.Token(me), "resources/read", new { uri = viewUri });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var content = (await McpHttp.MessageAsync(response)).GetProperty("result").GetProperty("contents")[0];
        content.GetProperty("uri").GetString().Should().Be(viewUri);
        content.GetProperty("mimeType").GetString().Should().Be(McpApps.HtmlMimeType);
        content.GetProperty("text").GetString().Should().StartWith("<!DOCTYPE html>");
    }

    [Theory]
    [InlineData(FlashcardsViewUri)]
    [InlineData(LeaderboardViewUri)]
    public async Task View_LoadsNothingFromOutside_NeverParsesContentAsMarkup_AndShowsToolErrors(string viewUri)
    {
        var (me, _) = await _factory.AddUserAsync();
        using var client = _factory.CreateClient();

        var response = await McpHttp.PostAsync(client, McpServerFactory.Token(me), "resources/read", new { uri = viewUri });
        var html = (await McpHttp.MessageAsync(response)).GetProperty("result").GetProperty("contents")[0].GetProperty("text").GetString()!;

        html.Should().NotContain("http://").And.NotContain("https://");
        html.Should().NotContain("innerHTML").And.NotContain("outerHTML").And.NotContain("insertAdjacentHTML").And.NotContain("document.write");
        html.Should().Contain("ui/initialize").And.Contain("ui/notifications/initialized").And.Contain("ui/notifications/tool-result");
        html.Should().Contain("result.isError", "a tool error shows its message instead of an empty view");
        html.Should().Contain("data-theme", "the view follows the host's light or dark theme");
    }

    [Theory]
    [InlineData(FlashcardsViewUri)]
    [InlineData(LeaderboardViewUri)]
    public async Task View_NeedsAValidTokenLikeEverythingElse(string viewUri)
    {
        using var client = _factory.CreateClient();

        var response = await McpHttp.PostAsync(client, token: null, "resources/read", new { uri = viewUri });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
