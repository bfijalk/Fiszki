namespace Fiszki.OAuth;

/// <summary>
/// The sign-in and consent pages only ever send the user back to the authorization endpoint of this app,
/// so a crafted return address cannot turn them into an open redirect.
/// </summary>
public static class OAuthReturnUrl
{
    public const string AuthorizationPath = "/" + OAuthServerSetup.AuthorizationEndpoint;

    public static bool IsSafe(string? returnUrl) =>
        !string.IsNullOrEmpty(returnUrl)
        && returnUrl.StartsWith(AuthorizationPath + "?", StringComparison.Ordinal)
        && !returnUrl.Contains('\\')
        && !returnUrl.Contains("//", StringComparison.Ordinal);
}
