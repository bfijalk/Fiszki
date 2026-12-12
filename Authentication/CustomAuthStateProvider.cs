using System.Security.Claims;
using Fiszki.Services.Models;
using Microsoft.AspNetCore.Components.Authorization;

namespace Fiszki.Authentication;

/// <summary>
/// Simple in-memory authentication state provider (MVP) modeled after MS docs: the signed-in user lives as long
/// as the Blazor circuit. Registered once per circuit both as <see cref="AuthenticationStateProvider"/> and as
/// <see cref="IUserSession"/>, so pages change the user through the interface and Blazor sees the change.
/// </summary>
public class CustomAuthStateProvider : AuthenticationStateProvider, IUserSession
{
    private ClaimsPrincipal _currentUser = new(new ClaimsIdentity());

    public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(_currentUser));

    public void MarkUserAsAuthenticated(UserDto user)
    {
        var identity = new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.Email),
            new Claim(ClaimTypes.Role, user.Role)
        }, authenticationType: "Custom");
        _currentUser = new ClaimsPrincipal(identity);
        NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());
    }

    public void MarkUserAsLoggedOut()
    {
        _currentUser = new ClaimsPrincipal(new ClaimsIdentity());
        NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());
    }
}
