using System.Net;
using FluentAssertions;
using Fiszki.Services.Interfaces;
using Fiszki.Services.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Fiszki.McpServer.Tests;

/// <summary>Spec mcp-server: "MCP endpoint and tool list" and "Scope check per tool" (task 3.3).</summary>
public class ScopeTests : IClassFixture<McpServerFactory>
{
    private readonly McpServerFactory _factory;

    public ScopeTests(McpServerFactory factory) => _factory = factory;

    [Theory]
    [InlineData("leaderboard:read", "get_user_flashcards", "flashcards:read")]
    [InlineData("flashcards:read", "get_leaderboard", "leaderboard:read")]
    public async Task MissingScope_Is403_NamingTheScope(string granted, string tool, string missing)
    {
        var (me, email) = await _factory.AddUserAsync();
        using var client = _factory.CreateClient();

        var response = await McpHttp.PostAsync(client, McpServerFactory.Token(me, scope: granted), "tools/call",
            new { name = tool, arguments = new { email } });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var challenge = response.Headers.WwwAuthenticate.ToString();
        challenge.Should().Contain("error=\"insufficient_scope\"").And.Contain($"scope=\"{missing}\"")
            .And.Contain("resource_metadata=\"https://mcp.fiszki.test/.well-known/oauth-protected-resource/mcp\"");
    }

    [Fact]
    public async Task ToolsList_ShowsBothToolsMarkedReadOnly_ToAnyValidToken()
    {
        var (me, _) = await _factory.AddUserAsync();
        using var client = _factory.CreateClient();

        var response = await McpHttp.PostAsync(client, McpServerFactory.Token(me, scope: "leaderboard:read"), "tools/list");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var tools = (await McpHttp.MessageAsync(response)).GetProperty("result").GetProperty("tools").EnumerateArray().ToList();
        tools.Select(t => t.GetProperty("name").GetString()).Should().BeEquivalentTo("get_leaderboard", "get_user_flashcards");
        tools.Should().OnlyContain(t => t.GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());
        tools.Select(t => t.TryGetProperty("outputSchema", out var schema)).Should().OnlyContain(hasSchema => hasSchema);
        var flashcards = tools.Single(t => t.GetProperty("name").GetString() == "get_user_flashcards");
        // email is optional: without it the tool reads the caller's own flashcards (task 8.4).
        var input = flashcards.GetProperty("inputSchema");
        input.GetProperty("properties").TryGetProperty("email", out _).Should().BeTrue();
        var required = input.TryGetProperty("required", out var list) ? list.EnumerateArray().Select(e => e.GetString()).ToList() : [];
        required.Should().NotContain("email");
        flashcards.GetProperty("description").GetString().Should().Contain("Leave email out");
    }
}

/// <summary>The MCP server with a leaderboard that always fails.</summary>
public sealed class FailingLeaderboardFactory : McpServerFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services => services.AddScoped<ILeaderboardService, ThrowingLeaderboard>());
    }

    private sealed class ThrowingLeaderboard : ILeaderboardService
    {
        public Task<LeaderboardPageDto> GetAsync(Guid currentUserId, int page = 1, CancellationToken ct = default) =>
            throw new InvalidOperationException("Microsoft.Data.SqlClient: connection refused to secret-db-host,1433");
    }
}

/// <summary>Spec mcp-server, "Errors reveal no internals" (task 3.4).</summary>
public class ErrorTests : IClassFixture<FailingLeaderboardFactory>
{
    private readonly FailingLeaderboardFactory _factory;

    public ErrorTests(FailingLeaderboardFactory factory) => _factory = factory;

    [Fact]
    public async Task UnexpectedFailure_IsAGenericToolError_WithoutTechnicalDetails()
    {
        var (me, _) = await _factory.AddUserAsync();
        using var client = _factory.CreateClient();

        var response = await McpHttp.PostAsync(client, McpServerFactory.Token(me), "tools/call", new { name = "get_leaderboard", arguments = new { } });

        var body = await response.Content.ReadAsStringAsync();
        body.Should().NotContain("SqlClient").And.NotContain("secret-db-host").And.NotContain("InvalidOperationException");
        var result = (await McpHttp.MessageAsync(response)).GetProperty("result");
        result.GetProperty("isError").GetBoolean().Should().BeTrue();
        result.GetProperty("content")[0].GetProperty("text").GetString()
            .Should().Be("The request could not be completed. Please try again later.");
    }
}
