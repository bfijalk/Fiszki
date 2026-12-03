namespace Fiszki.OAuth.ClientMetadata;

/// <summary>
/// Which redirect addresses a client may declare and how a requested address is matched against the
/// declared ones (spec oauth-authorization, "Redirect address rules"; RFC 8252 section 7.3).
/// </summary>
public static class RedirectUriRules
{
    private static readonly string[] LoopbackHosts = { "localhost", "127.0.0.1", "[::1]" };

    /// <summary>HTTPS anywhere, or plain HTTP to the user's own machine. No fragment.</summary>
    public static bool IsAllowed(string? value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || !string.IsNullOrEmpty(uri.Fragment))
        {
            return false;
        }

        return uri.Scheme == Uri.UriSchemeHttps || IsLoopback(uri);
    }

    /// <summary>Plain HTTP to <c>localhost</c>, <c>127.0.0.1</c> or <c>[::1]</c>.</summary>
    public static bool IsLoopback(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttp && LoopbackHosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// True when <paramref name="requested"/> equals one of <paramref name="declared"/> exactly, or when
    /// both are loopback addresses that differ only in the port.
    /// </summary>
    public static bool Matches(string requested, IEnumerable<string> declared)
    {
        if (!Uri.TryCreate(requested, UriKind.Absolute, out var requestedUri))
        {
            return false;
        }

        foreach (var candidate in declared)
        {
            if (string.Equals(candidate, requested, StringComparison.Ordinal))
            {
                return true;
            }

            if (Uri.TryCreate(candidate, UriKind.Absolute, out var declaredUri)
                && IsLoopback(declaredUri) && IsLoopback(requestedUri)
                && string.Equals(declaredUri.Host, requestedUri.Host, StringComparison.OrdinalIgnoreCase)
                && string.Equals(declaredUri.PathAndQuery, requestedUri.PathAndQuery, StringComparison.Ordinal)
                && string.IsNullOrEmpty(requestedUri.Fragment))
            {
                return true;
            }
        }

        return false;
    }
}
