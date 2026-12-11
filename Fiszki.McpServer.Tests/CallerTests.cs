using System.Net;
using FluentAssertions;
using Xunit;

namespace Fiszki.McpServer.Tests;

/// <summary>Spec mcp-server, "Token user must be an active user" (task 3.2).</summary>
public class CallerTests : IClassFixture<McpServerFactory>
{
    private readonly McpServerFactory _factory;

    public CallerTests(McpServerFactory factory) => _factory = factory;

    [Fact]
    public async Task TokenForAUserWhoDoesNotExist_Is401()
    {
        using var client = _factory.CreateClient();

        var response = await McpHttp.InitializeAsync(client, McpServerFactory.Token(Guid.NewGuid()));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TokenForAnInactiveUser_Is401()
    {
        var (userId, _) = await _factory.AddUserAsync(isActive: false);
        using var client = _factory.CreateClient();

        var response = await McpHttp.InitializeAsync(client, McpServerFactory.Token(userId));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task UserDeactivatedWhileTheTokenIsValid_LosesAccessAtOnce()
    {
        var (userId, _) = await _factory.AddUserAsync();
        var token = McpServerFactory.Token(userId);
        using var client = _factory.CreateClient();
        (await McpHttp.InitializeAsync(client, token)).StatusCode.Should().Be(HttpStatusCode.OK);

        await _factory.WithDatabaseAsync(async db =>
        {
            var user = await db.Users.FindAsync(userId);
            user!.IsActive = false;
            await db.SaveChangesAsync();
        });

        (await McpHttp.InitializeAsync(client, token)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
