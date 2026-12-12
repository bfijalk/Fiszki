namespace Fiszki.OAuth;

/// <summary>
/// The addresses of the OAuth endpoints, relative to the app root. Kept apart from the setup that maps them, so
/// the endpoints, pages and return-address checks can use them without depending on that setup.
/// </summary>
public static class OAuthPaths
{
    public const string AuthorizationEndpoint = "connect/authorize";
    public const string TokenEndpoint = "connect/token";
    public const string RevocationEndpoint = "connect/revoke";
}
