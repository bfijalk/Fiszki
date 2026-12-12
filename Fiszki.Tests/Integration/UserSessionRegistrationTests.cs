using System.Security.Claims;
using FluentAssertions;
using Fiszki.Authentication;
using Fiszki.Services.Models;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Fiszki.Tests.Integration;

/// <summary>
/// Pages sign the user in and out through <see cref="IUserSession"/>, while Blazor reads the user through
/// <see cref="AuthenticationStateProvider"/>: the app must register one object per circuit for both, or a login
/// would never reach the menu and the protected pages.
/// </summary>
public class UserSessionRegistrationTests : IClassFixture<FiszkiWebApplicationFactory>
{
    private readonly FiszkiWebApplicationFactory _factory;

    public UserSessionRegistrationTests(FiszkiWebApplicationFactory factory) => _factory = factory;

    private static UserDto User() => new(
        Guid.NewGuid(), "session@example.com", "User", true, DateTime.UtcNow, DateTime.UtcNow, 0, 0);

    [Fact]
    public void UserSession_AndAuthenticationStateProvider_AreTheSameObjectWithinACircuit()
    {
        using var scope = _factory.Services.CreateScope();

        var session = scope.ServiceProvider.GetRequiredService<IUserSession>();
        var provider = scope.ServiceProvider.GetRequiredService<AuthenticationStateProvider>();

        session.Should().BeSameAs(provider);
    }

    [Fact]
    public void EachCircuit_GetsItsOwnUserSession()
    {
        using var first = _factory.Services.CreateScope();
        using var second = _factory.Services.CreateScope();

        first.ServiceProvider.GetRequiredService<IUserSession>()
            .Should().NotBeSameAs(second.ServiceProvider.GetRequiredService<IUserSession>());
    }

    [Fact]
    public async Task SigningInAndOutThroughTheSession_ChangesTheStateBlazorReads()
    {
        using var scope = _factory.Services.CreateScope();
        var session = scope.ServiceProvider.GetRequiredService<IUserSession>();
        var provider = scope.ServiceProvider.GetRequiredService<AuthenticationStateProvider>();
        var user = User();

        session.MarkUserAsAuthenticated(user);
        var signedIn = (await provider.GetAuthenticationStateAsync()).User;

        signedIn.Identity!.IsAuthenticated.Should().BeTrue();
        signedIn.FindFirstValue(ClaimTypes.NameIdentifier).Should().Be(user.Id.ToString());
        signedIn.FindFirstValue(ClaimTypes.Name).Should().Be(user.Email);
        signedIn.FindFirstValue(ClaimTypes.Role).Should().Be(user.Role);

        session.MarkUserAsLoggedOut();
        var signedOut = (await provider.GetAuthenticationStateAsync()).User;

        signedOut.Identity!.IsAuthenticated.Should().BeFalse();
    }
}
