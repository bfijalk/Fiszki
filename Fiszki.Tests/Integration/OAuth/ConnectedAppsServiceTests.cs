using FluentAssertions;
using Fiszki.OAuth.ConnectedApps;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;
using Xunit;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Fiszki.Tests.Integration.OAuth;

/// <summary>
/// <see cref="ConnectedAppsService"/> on the real OpenIddict managers (task 7.1; spec connected-apps,
/// "List of connected apps" and "Disconnect an app").
/// </summary>
public class ConnectedAppsServiceTests : IClassFixture<OAuthWebApplicationFactory>
{
    private const string Callback = "https://callback.example.net/oauth";
    private const string Password = "Secret123";
    private readonly OAuthWebApplicationFactory _factory;

    public ConnectedAppsServiceTests(OAuthWebApplicationFactory factory) => _factory = factory;

    /// <summary>A new user who allows a new app; returns the user, the client and its token response.</summary>
    private async Task<(Guid UserId, string ClientId, string RefreshToken)> ConnectNewUserAsync(string appName)
    {
        var (userId, email) = await OAuthPages.AddUserAsync(_factory.Services, Password);
        var clientId = _factory.PublishClient(appName, redirectUris: Callback);
        var pkce = new PkceRequest();
        using var flow = new OAuthFlow(_factory);
        var code = await flow.GetCodeAsync(pkce.AuthorizeUrl(clientId, Callback, scope: "leaderboard:read flashcards:read offline_access"), email, Password);
        var tokens = await OAuthFlow.JsonAsync(await flow.ExchangeCodeAsync(clientId, code, pkce.Verifier, Callback));
        return (userId, clientId, tokens.GetProperty("refresh_token").GetString()!);
    }

    private async Task<T> WithServiceAsync<T>(Func<IConnectedAppsService, Task<T>> action)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<IConnectedAppsService>());
    }

    [Fact]
    public async Task List_ShowsTheAppWithNamePublisherScopesAndDate()
    {
        var before = DateTimeOffset.UtcNow.AddMinutes(-1);
        var (userId, _, _) = await ConnectNewUserAsync("Example Assistant");

        var apps = await WithServiceAsync(s => s.ListAsync(userId));

        var app = apps.Should().ContainSingle().Subject;
        app.Name.Should().Be("Example Assistant");
        app.Publisher.Should().Be("app.example.com");
        app.Scopes.Should().Equal("leaderboard:read", "flashcards:read", "offline_access");
        app.AllowedAt.Should().BeAfter(before);
    }

    [Fact]
    public async Task List_ShowsOnlyTheUsersOwnApps()
    {
        var (firstUser, _, _) = await ConnectNewUserAsync("First user's app");
        var (secondUser, _, _) = await ConnectNewUserAsync("Second user's app");

        var apps = await WithServiceAsync(s => s.ListAsync(firstUser));

        apps.Select(a => a.Name).Should().Equal("First user's app");
        (await WithServiceAsync(s => s.ListAsync(secondUser))).Select(a => a.Name).Should().Equal("Second user's app");
    }

    [Fact]
    public async Task List_IsEmptyForAUserWhoNeverAllowedAnApp()
    {
        var (userId, _) = await OAuthPages.AddUserAsync(_factory.Services, Password);

        (await WithServiceAsync(s => s.ListAsync(userId))).Should().BeEmpty();
    }

    [Fact]
    public async Task Disconnect_RevokesTheAuthorizationAndItsTokens()
    {
        var (userId, clientId, refreshToken) = await ConnectNewUserAsync("To be disconnected");
        var applicationId = (await WithServiceAsync(s => s.ListAsync(userId))).Single().ApplicationId;

        await WithServiceAsync(async s => { await s.DisconnectAsync(userId, applicationId); return 0; });

        (await WithServiceAsync(s => s.ListAsync(userId))).Should().BeEmpty();
        (await TokenStatusesAsync(applicationId)).Should().OnlyContain(status => status == Statuses.Revoked || status == Statuses.Redeemed);
        using var flow = new OAuthFlow(_factory);
        var refresh = await OAuthFlow.JsonAsync(await flow.RefreshAsync(clientId, refreshToken));
        refresh.GetProperty("error").GetString().Should().Be("invalid_grant");
    }

    [Fact]
    public async Task Disconnect_WithAnotherUsersId_ChangesNothing()
    {
        var (owner, clientId, refreshToken) = await ConnectNewUserAsync("Someone else's app");
        var (intruder, _) = await OAuthPages.AddUserAsync(_factory.Services, Password);
        var applicationId = (await WithServiceAsync(s => s.ListAsync(owner))).Single().ApplicationId;

        await WithServiceAsync(async s => { await s.DisconnectAsync(intruder, applicationId); return 0; });

        (await WithServiceAsync(s => s.ListAsync(owner))).Should().ContainSingle();
        using var flow = new OAuthFlow(_factory);
        var refresh = await flow.RefreshAsync(clientId, refreshToken);
        refresh.IsSuccessStatusCode.Should().BeTrue("the owner's connection is untouched");
    }

    /// <summary>An existing user allows one more new app; returns the client and its refresh token.</summary>
    private async Task<(string ClientId, string RefreshToken)> ConnectAsync(string email, string appName)
    {
        var clientId = _factory.PublishClient(appName, redirectUris: Callback);
        var pkce = new PkceRequest();
        using var flow = new OAuthFlow(_factory);
        var code = await flow.GetCodeAsync(pkce.AuthorizeUrl(clientId, Callback, scope: "leaderboard:read flashcards:read offline_access"), email, Password);
        var tokens = await OAuthFlow.JsonAsync(await flow.ExchangeCodeAsync(clientId, code, pkce.Verifier, Callback));
        return (clientId, tokens.GetProperty("refresh_token").GetString()!);
    }

    /// <summary>Spec account-settings, "Disconnecting connected apps on password change" (task 9.2).</summary>
    [Fact]
    public async Task DisconnectAll_RevokesEveryAppOfTheUser_AndNoneOfAnotherUser()
    {
        var (userId, email) = await OAuthPages.AddUserAsync(_factory.Services, Password);
        var first = await ConnectAsync(email, "First app");
        var second = await ConnectAsync(email, "Second app");
        var (otherUser, otherClientId, otherRefreshToken) = await ConnectNewUserAsync("Another user's app");

        var count = await WithServiceAsync(s => s.DisconnectAllAsync(userId));

        count.Should().Be(2);
        (await WithServiceAsync(s => s.ListAsync(userId))).Should().BeEmpty();
        using var flow = new OAuthFlow(_factory);
        foreach (var (clientId, refreshToken) in new[] { first, second })
        {
            var refresh = await OAuthFlow.JsonAsync(await flow.RefreshAsync(clientId, refreshToken));
            refresh.GetProperty("error").GetString().Should().Be("invalid_grant");
        }

        (await WithServiceAsync(s => s.ListAsync(otherUser))).Should().ContainSingle();
        (await flow.RefreshAsync(otherClientId, otherRefreshToken)).IsSuccessStatusCode.Should().BeTrue("another user's app is untouched");
    }

    [Fact]
    public async Task DisconnectAll_WithoutConnectedApps_ReturnsZero()
    {
        var (userId, _) = await OAuthPages.AddUserAsync(_factory.Services, Password);

        (await WithServiceAsync(s => s.DisconnectAllAsync(userId))).Should().Be(0);
    }

    private async Task<List<string?>> TokenStatusesAsync(string applicationId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();
        var statuses = new List<string?>();
        await foreach (var token in tokens.FindByApplicationIdAsync(applicationId))
        {
            statuses.Add(await tokens.GetStatusAsync(token));
        }
        return statuses;
    }
}
