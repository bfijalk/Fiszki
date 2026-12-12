using Fiszki.Services.Models;

namespace Fiszki.Authentication;

/// <summary>
/// The signed-in user of the current Blazor circuit, as pages change it: signing in after a successful login or
/// registration, signing out. Pages read the user through <c>AuthenticationStateProvider</c> or the cascading
/// authentication state.
/// </summary>
public interface IUserSession
{
    void MarkUserAsAuthenticated(UserDto user);

    void MarkUserAsLoggedOut();
}
