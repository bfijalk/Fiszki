using System.Security.Claims;
using Fiszki.Services.Models;
using Microsoft.AspNetCore.Components.Authorization;

namespace Fiszki.Authentication;

/// <summary>
/// Simple in-memory authentication state provider (MVP) modeled after MS docs: the signed-in user lives as long
/// as the Blazor circuit. Registered once per circuit both as <see cref="AuthenticationStateProvider"/> and as
/// <see cref="IUserSession"/>, so pages change the user through the interface and Blazor sees the change.
/// </summary>
public partial class CustomAuthStateProvider : AuthenticationStateProvider, IUserSession
{
    private readonly ILogger<CustomAuthStateProvider> _logger;
    private ClaimsPrincipal _currentUser = new(new ClaimsIdentity());

    public CustomAuthStateProvider(ILogger<CustomAuthStateProvider> logger) => _logger = logger;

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
        // The account id from NameIdentifier, before the claims are cleared; never the Name claim, which holds the
        // email address (change add-application-logging, design D1).
        if (Guid.TryParse(_currentUser.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var userId))
        {
            Log.UserSignedOut(_logger, userId);
        }

        _currentUser = new ClaimsPrincipal(new ClaimsIdentity());
        NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());
    }

    /// <summary>Log events of accounts and sign-in (2000 range; change add-application-logging, design D7).</summary>
    private static partial class Log
    {
        [LoggerMessage(EventId = 2006, Level = LogLevel.Information, Message = "User {UserId} signed out")]
        public static partial void UserSignedOut(ILogger logger, Guid userId);
    }
}
