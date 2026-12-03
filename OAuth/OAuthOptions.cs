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

    /// <summary>Base64-encoded PFX used to sign tokens in production.</summary>
    public string? SigningCertificate { get; set; }

    /// <summary>Password of <see cref="SigningCertificate"/>.</summary>
    public string? SigningCertificatePassword { get; set; }

    /// <summary>Base64-encoded PFX used to encrypt authorization codes and refresh tokens in production.</summary>
    public string? EncryptionCertificate { get; set; }

    /// <summary>Password of <see cref="EncryptionCertificate"/>.</summary>
    public string? EncryptionCertificatePassword { get; set; }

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
