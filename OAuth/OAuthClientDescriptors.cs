using Fiszki.OAuth.ClientMetadata;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Fiszki.OAuth;

/// <summary>
/// The one shape every OAuth client gets: public, explicit consent, PKCE, code and refresh grants and the
/// three scopes (design D5). Used for metadata-document clients and pre-registered clients alike.
/// </summary>
public static class OAuthClientDescriptors
{
    public static OpenIddictApplicationDescriptor Create(string clientId, string displayName, IEnumerable<string> redirectUris)
    {
        var descriptor = new OpenIddictApplicationDescriptor
        {
            ClientId = clientId,
            ClientType = ClientTypes.Public,
            ConsentType = ConsentTypes.Explicit,
            DisplayName = displayName,
        };

        foreach (var uri in redirectUris)
        {
            descriptor.RedirectUris.Add(new Uri(uri, UriKind.Absolute));
        }

        descriptor.Permissions.UnionWith(new[]
        {
            Permissions.Endpoints.Authorization,
            Permissions.Endpoints.Token,
            Permissions.Endpoints.Revocation,
            Permissions.GrantTypes.AuthorizationCode,
            Permissions.GrantTypes.RefreshToken,
            Permissions.ResponseTypes.Code,
            Permissions.Prefixes.Scope + OAuthScopes.LeaderboardRead,
            Permissions.Prefixes.Scope + OAuthScopes.FlashcardsRead,
            Permissions.Prefixes.Scope + Scopes.OfflineAccess,
        });
        descriptor.Requirements.Add(Requirements.Features.ProofKeyForCodeExchange);
        return descriptor;
    }

    /// <summary>Creates the application, or updates its name and redirect addresses when they changed.</summary>
    public static async Task UpsertAsync(IOpenIddictApplicationManager applications, OpenIddictApplicationDescriptor wanted, CancellationToken cancellationToken)
    {
        var existing = await applications.FindByClientIdAsync(wanted.ClientId!, cancellationToken);
        if (existing is null)
        {
            try
            {
                await applications.CreateAsync(wanted, cancellationToken);
            }
            catch (Exception ex) when (ex is DbUpdateException or OpenIddictExceptions.ConcurrencyException)
            {
                // Another request created the same client at the same moment; it has the same content.
            }
            return;
        }

        var current = new OpenIddictApplicationDescriptor();
        await applications.PopulateAsync(current, existing, cancellationToken);
        if (current.DisplayName == wanted.DisplayName && current.RedirectUris.SetEquals(wanted.RedirectUris))
        {
            return;
        }

        current.DisplayName = wanted.DisplayName;
        current.RedirectUris.Clear();
        current.RedirectUris.UnionWith(wanted.RedirectUris);
        await applications.PopulateAsync(existing, current, cancellationToken);
        await applications.UpdateAsync(existing, cancellationToken);
    }

    public static OpenIddictApplicationDescriptor FromDocument(ClientMetadataDocument document) =>
        Create(document.ClientId, document.ClientName, document.RedirectUris);
}
