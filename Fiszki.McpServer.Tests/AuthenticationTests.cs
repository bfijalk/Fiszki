using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using FluentAssertions;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Fiszki.McpServer.Tests;

/// <summary>
/// Spec mcp-server: "Protected resource metadata", "Requests without a valid token" and "Token audience"
/// (task 3.1).
/// </summary>
public class AuthenticationTests : IClassFixture<McpServerFactory>
{
    private readonly McpServerFactory _factory;

    public AuthenticationTests(McpServerFactory factory) => _factory = factory;

    [Fact]
    public async Task NoToken_Is401_PointingAtTheResourceMetadata()
    {
        using var client = _factory.CreateClient();

        var response = await McpHttp.InitializeAsync(client, token: null);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var challenge = response.Headers.WwwAuthenticate.ToString();
        challenge.Should().StartWith("Bearer").And.Contain("resource_metadata=\"").And.Contain("/.well-known/oauth-protected-resource/mcp\"");
    }

    [Fact]
    public async Task ValidToken_IsAccepted()
    {
        var (userId, _) = await _factory.AddUserAsync();
        using var client = _factory.CreateClient();

        var response = await McpHttp.InitializeAsync(client, McpServerFactory.Token(userId));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await McpHttp.MessageAsync(response)).GetProperty("result").GetProperty("serverInfo").GetProperty("name").GetString()
            .Should().Be("Fiszki");
    }

    [Fact]
    public async Task ExpiredToken_Is401()
    {
        var (userId, _) = await _factory.AddUserAsync();
        using var client = _factory.CreateClient();

        var response = await McpHttp.InitializeAsync(client, McpServerFactory.Token(userId, expires: DateTime.UtcNow.AddMinutes(-5)));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TokenFromAnotherIssuer_Is401()
    {
        var (userId, _) = await _factory.AddUserAsync();
        var foreignKey = new RsaSecurityKey(RSA.Create(2048)) { KeyId = "someone-else" };
        using var client = _factory.CreateClient();

        var response = await McpHttp.InitializeAsync(client,
            McpServerFactory.Token(userId, issuer: "https://evil.example.com/", key: foreignKey));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // Signed with the trusted key, so only the issuer check can refuse it. The issuer is compared exactly:
    // without its trailing slash it is another issuer.
    [Theory]
    [InlineData("https://evil.example.com/")]
    [InlineData("https://fiszki.test")]
    public async Task TokenWithTheRightSignatureButAnotherIssuer_Is401(string issuer)
    {
        var (userId, _) = await _factory.AddUserAsync();
        using var client = _factory.CreateClient();

        var response = await McpHttp.InitializeAsync(client, McpServerFactory.Token(userId, issuer: issuer));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TokenWithTheRightIssuerButAForeignSignature_Is401()
    {
        var (userId, _) = await _factory.AddUserAsync();
        var foreignKey = new RsaSecurityKey(RSA.Create(2048)) { KeyId = McpServerFactory.SigningKey.KeyId };
        using var client = _factory.CreateClient();

        var response = await McpHttp.InitializeAsync(client, McpServerFactory.Token(userId, key: foreignKey));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TokenForAnotherResource_Is401()
    {
        var (userId, _) = await _factory.AddUserAsync();
        using var client = _factory.CreateClient();

        var response = await McpHttp.InitializeAsync(client, McpServerFactory.Token(userId, audience: "https://other.example.com/mcp"));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ProtectedResourceMetadata_NamesTheResourceTheIssuerAndTheScopes()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/.well-known/oauth-protected-resource/mcp");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var metadata = json.RootElement;
        metadata.GetProperty("resource").GetString().Should().Be(McpServerFactory.Resource);
        metadata.GetProperty("authorization_servers").EnumerateArray().Select(e => e.GetString()).Should().Equal(McpServerFactory.Issuer);
        metadata.GetProperty("scopes_supported").EnumerateArray().Select(e => e.GetString())
            .Should().BeEquivalentTo("leaderboard:read", "flashcards:read");
    }
}
