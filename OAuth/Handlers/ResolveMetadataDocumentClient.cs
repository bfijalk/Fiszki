using Fiszki.OAuth.ClientMetadata;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace Fiszki.OAuth.Handlers;

/// <summary>
/// Turns a client id that is a metadata document address into an OpenIddict application before
/// OpenIddict validates the client, on the authorization, token and revocation endpoints (design D5,
/// task 1.1). Other client ids are left to OpenIddict, which knows only pre-registered clients.
/// </summary>
public sealed class ResolveMetadataDocumentClient : IOpenIddictServerHandler<ProcessAuthenticationContext>
{
    public static readonly int Order = OpenIddictServerHandlers.ValidateClientId.Descriptor.Order - 1_000;

    private readonly IClientMetadataDocumentResolver _resolver;
    private readonly IOpenIddictApplicationManager _applications;

    public ResolveMetadataDocumentClient(IClientMetadataDocumentResolver resolver, IOpenIddictApplicationManager applications)
    {
        _resolver = resolver;
        _applications = applications;
    }

    public async ValueTask HandleAsync(ProcessAuthenticationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var clientId = context.Request?.ClientId;
        if (!ClientMetadataDocumentResolver.IsMetadataDocumentClientId(clientId))
        {
            return;
        }

        var resolution = await _resolver.ResolveAsync(clientId!, context.CancellationToken);
        if (!resolution.Succeeded)
        {
            // The redirect address is not validated yet, so OpenIddict answers locally and never redirects.
            context.Reject(
                error: Errors.InvalidClient,
                description: "The client metadata document could not be used: " + resolution.Error);
            return;
        }

        await OAuthClientDescriptors.UpsertAsync(
            _applications, OAuthClientDescriptors.FromDocument(resolution.Document!), context.CancellationToken);
    }
}
