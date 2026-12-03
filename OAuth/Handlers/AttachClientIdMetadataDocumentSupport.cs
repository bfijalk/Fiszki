using OpenIddict.Server;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace Fiszki.OAuth.Handlers;

/// <summary>
/// Adds <c>client_id_metadata_document_supported: true</c> to the server metadata, so MCP hosts identify
/// themselves with a Client ID Metadata Document (design D5). OpenIddict does not know this field.
/// </summary>
public sealed class AttachClientIdMetadataDocumentSupport : IOpenIddictServerHandler<HandleConfigurationRequestContext>
{
    public const string MetadataName = "client_id_metadata_document_supported";

    /// <summary>Runs after OpenIddict's own discovery handlers.</summary>
    public static readonly int Order =
        OpenIddictServerHandlers.Discovery.AttachClientAuthenticationMethods.Descriptor.Order + 1_000;

    public ValueTask HandleAsync(HandleConfigurationRequestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Metadata[MetadataName] = true;
        return ValueTask.CompletedTask;
    }
}
