using FluentAssertions;
using Fiszki.Database;
using Fiszki.OAuth;
using Fiszki.OAuth.ConnectedApps;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;
using Xunit;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Fiszki.DatabaseTests;

/// <summary>
/// OpenIddict's Entity Framework Core store on SQL Server, with the retries the applications use: OpenIddict runs
/// transactions of its own, which a retrying strategy refuses unless they go through it (design D1).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class OpenIddictStoreTests(SqlServerFixture sql) : IAsyncLifetime
{
    private ServiceProvider _services = null!;

    public Task InitializeAsync()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<FiszkiDbContext>(o => o.UseSqlServer(
            sql.ConnectionString(SqlServerFixture.SharedDatabase), s => s.EnableRetryOnFailure()));
        services.AddOpenIddict().AddCore(core => core.UseEntityFrameworkCore().UseDbContext<FiszkiDbContext>());
        services.AddScoped<IConnectedAppsService, ConnectedAppsService>();
        _services = services.BuildServiceProvider();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _services.DisposeAsync();

    [Fact]
    public async Task TheStore_UsesTheRetryingStrategy()
    {
        await using var scope = _services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FiszkiDbContext>();
        db.Database.CreateExecutionStrategy().RetriesOnFailure.Should().BeTrue();
    }

    [Fact]
    public async Task PreRegisteredClient_IsCreatedAndThenUpdated()
    {
        var clientId = "test-client-" + Guid.NewGuid().ToString("N");
        await using (var scope = _services.CreateAsyncScope())
        {
            var applications = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
            await OAuthClientDescriptors.UpsertAsync(applications,
                OAuthClientDescriptors.Create(clientId, "Before", ["http://127.0.0.1/callback"]), CancellationToken.None);
            await OAuthClientDescriptors.UpsertAsync(applications,
                OAuthClientDescriptors.Create(clientId, "After", ["http://127.0.0.1/callback", "http://127.0.0.1/other"]),
                CancellationToken.None);
        }

        await using (var scope = _services.CreateAsyncScope())
        {
            var applications = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
            var application = await applications.FindByClientIdAsync(clientId);
            application.Should().NotBeNull();
            (await applications.GetDisplayNameAsync(application!)).Should().Be("After");
            (await applications.GetRedirectUrisAsync(application!)).Should()
                .BeEquivalentTo(["http://127.0.0.1/callback", "http://127.0.0.1/other"]);
        }
    }

    [Fact]
    public async Task ConnectedApp_IsListedWithItsDate_AndDisconnectingRevokesItsTokens()
    {
        var userId = Guid.NewGuid();
        var allowedAt = DateTimeOffset.UtcNow.AddMinutes(-5);
        var (applicationId, authorizationId, tokenIds) = await ConnectAsync(userId, allowedAt);

        await using (var scope = _services.CreateAsyncScope())
        {
            var apps = await scope.ServiceProvider.GetRequiredService<IConnectedAppsService>().ListAsync(userId);
            var app = apps.Should().ContainSingle().Subject;
            app.ApplicationId.Should().Be(applicationId);
            app.Scopes.Should().Equal("leaderboard:read", "flashcards:read", "offline_access");
            app.AllowedAt!.Value.Offset.Should().Be(TimeSpan.Zero);
            app.AllowedAt.Value.Should().BeCloseTo(allowedAt, TimeSpan.FromSeconds(1));
        }

        await using (var scope = _services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IConnectedAppsService>().DisconnectAsync(userId, applicationId);
        }

        await using (var scope = _services.CreateAsyncScope())
        {
            var authorizations = scope.ServiceProvider.GetRequiredService<IOpenIddictAuthorizationManager>();
            var tokens = scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();
            var authorization = await authorizations.FindByIdAsync(authorizationId);
            (await authorizations.HasStatusAsync(authorization!, Statuses.Revoked)).Should().BeTrue();
            foreach (var tokenId in tokenIds)
            {
                (await tokens.HasStatusAsync((await tokens.FindByIdAsync(tokenId))!, Statuses.Revoked)).Should().BeTrue();
            }
            (await scope.ServiceProvider.GetRequiredService<IConnectedAppsService>().ListAsync(userId)).Should().BeEmpty();
        }
    }

    [Fact]
    public async Task RedeemingAToken_MarksItRedeemedOnce()
    {
        var (_, _, tokenIds) = await ConnectAsync(Guid.NewGuid(), DateTimeOffset.UtcNow);

        await using var scope = _services.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();
        var token = await tokens.FindByIdAsync(tokenIds[0]);

        (await tokens.TryRedeemAsync(token!)).Should().BeTrue();
        (await tokens.HasStatusAsync(token!, Statuses.Redeemed)).Should().BeTrue();
        (await tokens.GetRedemptionDateAsync(token!))!.Value.Offset.Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public async Task DisconnectingAllApps_RevokesEveryAppOfTheUser()
    {
        var userId = Guid.NewGuid();
        var (_, _, firstTokens) = await ConnectAsync(userId, DateTimeOffset.UtcNow.AddMinutes(-2));
        var (_, _, secondTokens) = await ConnectAsync(userId, DateTimeOffset.UtcNow.AddMinutes(-1));

        await using var scope = _services.CreateAsyncScope();
        var connectedApps = scope.ServiceProvider.GetRequiredService<IConnectedAppsService>();
        (await connectedApps.ListAsync(userId)).Should().HaveCount(2);

        (await connectedApps.DisconnectAllAsync(userId)).Should().Be(2, "it returns the number of apps disconnected");
        (await connectedApps.ListAsync(userId)).Should().BeEmpty();
        var tokens = scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();
        foreach (var tokenId in firstTokens.Concat(secondTokens))
        {
            (await tokens.HasStatusAsync((await tokens.FindByIdAsync(tokenId))!, Statuses.Revoked)).Should().BeTrue();
        }
    }

    /// <summary>An application the user allowed, with a permanent authorization and a refresh and an access token.</summary>
    private async Task<(string ApplicationId, string AuthorizationId, List<string> TokenIds)> ConnectAsync(
        Guid userId, DateTimeOffset allowedAt)
    {
        await using var scope = _services.CreateAsyncScope();
        var applications = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        var authorizations = scope.ServiceProvider.GetRequiredService<IOpenIddictAuthorizationManager>();
        var tokens = scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();

        var application = await applications.CreateAsync(OAuthClientDescriptors.Create(
            "https://app.example.com/" + Guid.NewGuid().ToString("N"), "Example Assistant", ["https://app.example.com/callback"]));
        var applicationId = (await applications.GetIdAsync(application))!;

        var authorizationDescriptor = new OpenIddictAuthorizationDescriptor
        {
            ApplicationId = applicationId,
            Subject = userId.ToString(),
            Status = Statuses.Valid,
            Type = AuthorizationTypes.Permanent,
            CreationDate = allowedAt,
        };
        authorizationDescriptor.Scopes.UnionWith(["leaderboard:read", "flashcards:read", "offline_access"]);
        var authorization = await authorizations.CreateAsync(authorizationDescriptor);
        var authorizationId = (await authorizations.GetIdAsync(authorization))!;

        var tokenIds = new List<string>();
        foreach (var type in new[] { TokenTypeHints.RefreshToken, TokenTypeHints.AccessToken })
        {
            var token = await tokens.CreateAsync(new OpenIddictTokenDescriptor
            {
                ApplicationId = applicationId,
                AuthorizationId = authorizationId,
                Subject = userId.ToString(),
                Status = Statuses.Valid,
                Type = type,
                CreationDate = allowedAt,
                ExpirationDate = allowedAt.AddDays(30),
                ReferenceId = Guid.NewGuid().ToString("N"),
            });
            tokenIds.Add((await tokens.GetIdAsync(token))!);
        }
        return (applicationId, authorizationId, tokenIds);
    }
}
