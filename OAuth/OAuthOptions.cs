namespace Fiszki.OAuth;

/// <summary>
/// Settings of the OAuth 2.1 authorization server (configuration section <c>OAuth</c>).
/// </summary>
public sealed class OAuthOptions
{
    public const string SectionName = "OAuth";

    /// <summary>Public base address of the web app, used as the token issuer. Inferred from the request when empty.</summary>
    public string? Issuer { get; set; }

    /// <summary>Resource addresses tokens may be issued for: the MCP server's <c>/mcp</c> address. The first one is the default.</summary>
    public List<string> Resources { get; set; } = new();

    /// <summary>
    /// RSA private key (at least 2048 bits) in PEM, or that PEM encoded in base64, used to sign tokens in
    /// production. Loaded into memory, never through a certificate store (see <see cref="OAuthKeys"/>).
    /// </summary>
    public string? SigningKey { get; set; }

    /// <summary>256-bit key in base64 used to encrypt authorization codes and refresh tokens in production.</summary>
    public string? EncryptionKey { get; set; }

    /// <summary>Clients with plain client ids, registered by the operator. Empty in production.</summary>
    public List<PreRegisteredClient> PreRegisteredClients { get; set; } = new();
}

/// <summary>A public OAuth client registered in configuration instead of by a metadata document.</summary>
public sealed class PreRegisteredClient
{
    public string ClientId { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public List<string> RedirectUris { get; set; } = new();
}

/// <summary>The scopes the authorization server supports. None of them allows changing data.</summary>
public static class OAuthScopes
{
    public const string LeaderboardRead = "leaderboard:read";
    public const string FlashcardsRead = "flashcards:read";
}
