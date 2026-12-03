using System.Net;
using System.Text.Json;
using FluentAssertions;
using Fiszki.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;
using Xunit;

namespace Fiszki.Tests.Integration.OAuth;

/// <summary>
/// Spec oauth-authorization: "Authorization code with PKCE" (token side), "Access token audience",
/// "Access token content and lifetime", "Refresh tokens" and "Token revocation by the client" (task 6.4).
/// </summary>
public class TokenEndpointTests : IClassFixture<OAuthWebApplicationFactory>
{
    private const string Callback = "https://callback.example.net/oauth";
    private const string AllScopes = "leaderboard:read flashcards:read offline_access";
    private readonly OAuthWebApplicationFactory _factory;

    public TokenEndpointTests(OAuthWebApplicationFactory factory) => _factory = factory;

    /// <summary>Runs the whole flow for a fresh client and returns its token response.</summary>
    private async Task<(string ClientId, JsonElement Tokens)> ConnectAsync(
        string scope = AllScopes, string? resource = FiszkiWebApplicationFactory.McpResource,
        string email = OAuthPages.SeededEmail, string password = OAuthPages.SeededPassword)
    {
        var clientId = _factory.PublishClient(redirectUris: Callback);
        var pkce = new PkceRequest();
        using var flow = new OAuthFlow(_factory);
        var code = await flow.GetCodeAsync(pkce.AuthorizeUrl(clientId, Callback, scope: scope, resource: resource), email, password);
        var response = await flow.ExchangeCodeAsync(clientId, code, pkce.Verifier, Callback);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (clientId, await OAuthFlow.JsonAsync(response));
    }

    [Fact]
    public async Task AccessToken_CarriesOnlyTheUserIdScopesAndAudience_AndLasts15Minutes()
    {
        var seededUserId = await UserIdAsync(OAuthPages.SeededEmail);

        var (_, tokens) = await ConnectAsync();

        tokens.GetProperty("token_type").GetString().Should().Be("Bearer");
        tokens.GetProperty("expires_in").GetInt32().Should().BeInRange(899, 900);
        var claims = OAuthFlow.JwtPayload(tokens.GetProperty("access_token").GetString()!);
        claims.GetProperty("sub").GetString().Should().Be(seededUserId.ToString());
        claims.GetProperty("scope").GetString()!.Split(' ').Should().BeEquivalentTo("leaderboard:read", "flashcards:read", "offline_access");
        AudienceOf(claims).Should().Equal(FiszkiWebApplicationFactory.McpResource);
        (claims.GetProperty("exp").GetInt64() - claims.GetProperty("iat").GetInt64()).Should().Be(900);

        var raw = claims.GetRawText();
        raw.Should().NotContain("@example.com", "the token carries no email");
        claims.TryGetProperty("email", out _).Should().BeFalse();
        claims.TryGetProperty("name", out _).Should().BeFalse();
    }

    [Fact]
    public async Task NoResource_GetsATokenForTheMcpServer()
    {
        var (_, tokens) = await ConnectAsync(resource: null);

        AudienceOf(OAuthFlow.JwtPayload(tokens.GetProperty("access_token").GetString()!))
            .Should().Equal(FiszkiWebApplicationFactory.McpResource);
    }

    [Fact]
    public async Task WithoutOfflineAccess_NoRefreshTokenIsIssued()
    {
        var (_, tokens) = await ConnectAsync(scope: "leaderboard:read");

        tokens.TryGetProperty("refresh_token", out _).Should().BeFalse();
    }

    [Fact]
    public async Task WrongVerifier_IsInvalidGrant()
    {
        var clientId = _factory.PublishClient(redirectUris: Callback);
        var pkce = new PkceRequest();
        using var flow = new OAuthFlow(_factory);
        var code = await flow.GetCodeAsync(pkce.AuthorizeUrl(clientId, Callback));

        var response = await flow.ExchangeCodeAsync(clientId, code, new PkceRequest().Verifier, Callback);

        (await OAuthFlow.JsonAsync(response)).GetProperty("error").GetString().Should().Be("invalid_grant");
    }

    [Fact]
    public async Task CodeUsedTwice_IsInvalidGrant()
    {
        var clientId = _factory.PublishClient(redirectUris: Callback);
        var pkce = new PkceRequest();
        using var flow = new OAuthFlow(_factory);
        var code = await flow.GetCodeAsync(pkce.AuthorizeUrl(clientId, Callback));
        (await flow.ExchangeCodeAsync(clientId, code, pkce.Verifier, Callback)).StatusCode.Should().Be(HttpStatusCode.OK);

        var second = await flow.ExchangeCodeAsync(clientId, code, pkce.Verifier, Callback);

        (await OAuthFlow.JsonAsync(second)).GetProperty("error").GetString().Should().Be("invalid_grant");
    }

    [Fact]
    public async Task RefreshToken_Rotates_AndTheOldOneIsDeadAtOnce()
    {
        var (clientId, tokens) = await ConnectAsync();
        var oldRefreshToken = tokens.GetProperty("refresh_token").GetString()!;
        using var flow = new OAuthFlow(_factory);

        var refreshed = await flow.RefreshAsync(clientId, oldRefreshToken);
        refreshed.StatusCode.Should().Be(HttpStatusCode.OK);
        var newRefreshToken = (await OAuthFlow.JsonAsync(refreshed)).GetProperty("refresh_token").GetString();
        newRefreshToken.Should().NotBe(oldRefreshToken);

        var reused = await flow.RefreshAsync(clientId, oldRefreshToken);

        (await OAuthFlow.JsonAsync(reused)).GetProperty("error").GetString().Should().Be("invalid_grant");
    }

    [Fact]
    public async Task RevokedAuthorization_RefreshIsInvalidGrant()
    {
        var (clientId, tokens) = await ConnectAsync();
        await RevokeAuthorizationsAsync(clientId);
        using var flow = new OAuthFlow(_factory);

        var response = await flow.RefreshAsync(clientId, tokens.GetProperty("refresh_token").GetString()!);

        (await OAuthFlow.JsonAsync(response)).GetProperty("error").GetString().Should().Be("invalid_grant");
    }

    [Fact]
    public async Task InactiveAccount_RefreshIsInvalidGrant()
    {
        var (userId, email) = await OAuthPages.AddUserAsync(_factory.Services, "Secret123");
        var (clientId, tokens) = await ConnectAsync(email: email, password: "Secret123");
        await SetActiveAsync(userId, false);
        using var flow = new OAuthFlow(_factory);

        var response = await flow.RefreshAsync(clientId, tokens.GetProperty("refresh_token").GetString()!);

        (await OAuthFlow.JsonAsync(response)).GetProperty("error").GetString().Should().Be("invalid_grant");
    }

    [Fact]
    public async Task ClientRevokesItsRefreshToken_ItIsNotAcceptedAgain()
    {
        var (clientId, tokens) = await ConnectAsync();
        var refreshToken = tokens.GetProperty("refresh_token").GetString()!;
        using var flow = new OAuthFlow(_factory);

        var revoke = await flow.Browser.PostAsync("/connect/revoke", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = clientId,
            ["token"] = refreshToken,
            ["token_type_hint"] = "refresh_token",
        }));
        revoke.StatusCode.Should().Be(HttpStatusCode.OK);

        var response = await flow.RefreshAsync(clientId, refreshToken);

        (await OAuthFlow.JsonAsync(response)).GetProperty("error").GetString().Should().Be("invalid_grant");
    }

    private static string[] AudienceOf(JsonElement claims)
    {
        var aud = claims.GetProperty("aud");
        return aud.ValueKind == JsonValueKind.Array
            ? aud.EnumerateArray().Select(a => a.GetString()!).ToArray()
            : new[] { aud.GetString()! };
    }

    private async Task<Guid> UserIdAsync(string email)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FiszkiDbContext>();
        return (await db.Users.SingleAsync(u => u.Email == email)).Id;
    }

    private async Task SetActiveAsync(Guid userId, bool isActive)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FiszkiDbContext>();
        var user = await db.Users.SingleAsync(u => u.Id == userId);
        user.IsActive = isActive;
        await db.SaveChangesAsync();
    }

    private async Task RevokeAuthorizationsAsync(string clientId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var applications = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        var authorizations = scope.ServiceProvider.GetRequiredService<IOpenIddictAuthorizationManager>();
        var application = await applications.FindByClientIdAsync(clientId);
        var applicationId = await applications.GetIdAsync(application!);
        await foreach (var authorization in authorizations.FindByApplicationIdAsync(applicationId!))
        {
            await authorizations.TryRevokeAsync(authorization);
        }
    }
}
