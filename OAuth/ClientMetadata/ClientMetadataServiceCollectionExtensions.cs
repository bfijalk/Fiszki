namespace Fiszki.OAuth.ClientMetadata;

public static class ClientMetadataServiceCollectionExtensions
{
    /// <summary>Registers the metadata document resolver and its locked-down HTTP client (design D5).</summary>
    public static IServiceCollection AddClientMetadataDocuments(this IServiceCollection services)
    {
        services.AddMemoryCache();
        services.AddSingleton(new ClientMetadataFetchOptions());
        services.AddHttpClient(ClientMetadataDocumentResolver.HttpClientName, client =>
            {
                // The resolver applies its own 5-second limit; this is only a backstop.
                client.Timeout = TimeSpan.FromSeconds(30);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Fiszki-OAuth/1.0");
            })
            .ConfigurePrimaryHttpMessageHandler(() => ClientMetadataDocumentResolver.CreateHandler());
        services.AddSingleton<IClientMetadataDocumentResolver, ClientMetadataDocumentResolver>();
        return services;
    }
}
