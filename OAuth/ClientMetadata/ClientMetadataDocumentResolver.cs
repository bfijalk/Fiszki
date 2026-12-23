using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;

namespace Fiszki.OAuth.ClientMetadata;

/// <summary>A validated Client ID Metadata Document.</summary>
public sealed record ClientMetadataDocument(string ClientId, string ClientName, IReadOnlyList<string> RedirectUris)
{
    /// <summary>The host that served the document, proven by the fetch (shown on the consent page).</summary>
    public string Publisher => new Uri(ClientId).Host;
}

/// <summary>The outcome of resolving a client id: a document, or why there is none.</summary>
public sealed record ClientMetadataResolution(ClientMetadataDocument? Document, string? Error)
{
    public bool Succeeded => Document is not null;
    public static ClientMetadataResolution Success(ClientMetadataDocument document) => new(document, null);
    public static ClientMetadataResolution Failure(string error) => new(null, error);
}

/// <summary>Limits for fetching metadata documents (design D5). Tests may shorten them.</summary>
public sealed class ClientMetadataFetchOptions
{
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(5);
    public int MaxBytes { get; set; } = 5 * 1024;
    public TimeSpan DefaultCacheDuration { get; set; } = TimeSpan.FromHours(1);
    public TimeSpan MaxCacheDuration { get; set; } = TimeSpan.FromHours(24);
    public TimeSpan FailureCacheDuration { get; set; } = TimeSpan.FromMinutes(1);
    public int MaxNameLength { get; set; } = 100;
}

public interface IClientMetadataDocumentResolver
{
    Task<ClientMetadataResolution> ResolveAsync(string clientId, CancellationToken cancellationToken);
}

/// <summary>
/// Fetches, validates and caches Client ID Metadata Documents (spec oauth-authorization, "Clients
/// identified by a metadata document" and "Safe fetching of metadata documents"; design D5).
/// </summary>
public sealed partial class ClientMetadataDocumentResolver : IClientMetadataDocumentResolver
{
    public const string HttpClientName = "ClientMetadataDocuments";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IMemoryCache _cache;
    private readonly ClientMetadataFetchOptions _options;
    private readonly ILogger<ClientMetadataDocumentResolver> _logger;

    public ClientMetadataDocumentResolver(
        IHttpClientFactory httpClientFactory,
        IMemoryCache cache,
        ClientMetadataFetchOptions options,
        ILogger<ClientMetadataDocumentResolver> logger)
    {
        _httpClientFactory = httpClientFactory;
        _cache = cache;
        _options = options;
        _logger = logger;
    }

    /// <summary>
    /// True when the client id has the form of a metadata document address: HTTPS, a path, no user
    /// information, no fragment, no dot segments, at most the length the database stores.
    /// </summary>
    public static bool IsMetadataDocumentClientId(string? clientId)
    {
        if (string.IsNullOrEmpty(clientId) || clientId.Length > Database.FiszkiDbContext.ClientIdMaxLength)
        {
            return false;
        }

        if (!Uri.TryCreate(clientId, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            return false;
        }

        var hasPath = uri.AbsolutePath.Length > 1;
        var hasDotSegment = clientId.Contains("/./", StringComparison.Ordinal) || clientId.Contains("/../", StringComparison.Ordinal)
                            || clientId.EndsWith("/.", StringComparison.Ordinal) || clientId.EndsWith("/..", StringComparison.Ordinal);
        return hasPath && !hasDotSegment && string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Fragment);
    }

    public async Task<ClientMetadataResolution> ResolveAsync(string clientId, CancellationToken cancellationToken)
    {
        if (!IsMetadataDocumentClientId(clientId))
        {
            return ClientMetadataResolution.Failure("The client id is not a metadata document address.");
        }

        var cacheKey = "client-metadata:" + clientId;
        if (_cache.TryGetValue(cacheKey, out ClientMetadataResolution? cached) && cached is not null)
        {
            return cached;
        }

        var (resolution, cacheFor) = await FetchAsync(clientId, cancellationToken);
        if (!resolution.Succeeded)
        {
            Log.ClientMetadataDocumentRefused(_logger, clientId, resolution.Error);
            cacheFor = _options.FailureCacheDuration;
        }
        else
        {
            // Fetched, not from the cache: the first use of the client, or its first use since the cache expired.
            Log.ClientMetadataDocumentResolved(_logger, clientId);
        }

        if (cacheFor > TimeSpan.Zero)
        {
            _cache.Set(cacheKey, resolution, cacheFor);
        }

        return resolution;
    }

    private async Task<(ClientMetadataResolution, TimeSpan)> FetchAsync(string clientId, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.Timeout);

        try
        {
            var client = _httpClientFactory.CreateClient(HttpClientName);
            using var request = new HttpRequestMessage(HttpMethod.Get, clientId);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                // Redirects are not followed (AllowAutoRedirect is off), so they end here too.
                return (ClientMetadataResolution.Failure($"The document address answered {(int)response.StatusCode}."), TimeSpan.Zero);
            }

            if (response.Content.Headers.ContentLength > _options.MaxBytes)
            {
                return (ClientMetadataResolution.Failure("The document is too large."), TimeSpan.Zero);
            }

            var body = await ReadLimitedAsync(response.Content, timeout.Token);
            if (body is null)
            {
                return (ClientMetadataResolution.Failure("The document is too large."), TimeSpan.Zero);
            }

            var validation = Validate(clientId, body);
            return (validation, validation.Succeeded ? CacheDuration(response.Headers.CacheControl) : TimeSpan.Zero);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (ClientMetadataResolution.Failure("Fetching the document timed out."), TimeSpan.Zero);
        }
        catch (HttpRequestException ex)
        {
            return (ClientMetadataResolution.Failure("The document could not be fetched: " + ex.Message), TimeSpan.Zero);
        }
    }

    private async Task<byte[]?> ReadLimitedAsync(HttpContent content, CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        var buffer = new byte[_options.MaxBytes + 1];
        var total = 0;
        int read;
        while (total < buffer.Length && (read = await stream.ReadAsync(buffer.AsMemory(total), cancellationToken)) > 0)
        {
            total += read;
        }

        return total > _options.MaxBytes ? null : buffer[..total];
    }

    private ClientMetadataResolution Validate(string clientId, byte[] body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return ClientMetadataResolution.Failure("The document is not a JSON object.");
            }

            var documentClientId = GetString(root, "client_id");
            if (!string.Equals(documentClientId, clientId, StringComparison.Ordinal))
            {
                return ClientMetadataResolution.Failure("The document's client_id does not match its address.");
            }

            var name = GetString(root, "client_name")?.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > _options.MaxNameLength)
            {
                return ClientMetadataResolution.Failure("The document has no valid client_name.");
            }

            if (!root.TryGetProperty("redirect_uris", out var uris) || uris.ValueKind != JsonValueKind.Array || uris.GetArrayLength() == 0)
            {
                return ClientMetadataResolution.Failure("The document has no redirect_uris.");
            }

            var redirectUris = new List<string>();
            foreach (var item in uris.EnumerateArray())
            {
                var value = item.ValueKind == JsonValueKind.String ? item.GetString() : null;
                if (!RedirectUriRules.IsAllowed(value))
                {
                    return ClientMetadataResolution.Failure("The document declares a redirect address that is neither HTTPS nor loopback.");
                }
                redirectUris.Add(value!);
            }

            // token_endpoint_auth_method is ignored on purpose: every client is public (design D5).
            return ClientMetadataResolution.Success(new ClientMetadataDocument(clientId, name, redirectUris));
        }
        catch (JsonException)
        {
            return ClientMetadataResolution.Failure("The document is not valid JSON.");
        }
    }

    private static string? GetString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>The document's own max-age when it says so, at most 24 hours; 1 hour without one.</summary>
    private TimeSpan CacheDuration(CacheControlHeaderValue? cacheControl)
    {
        if (cacheControl is null)
        {
            return _options.DefaultCacheDuration;
        }

        if (cacheControl.NoStore || cacheControl.NoCache)
        {
            return TimeSpan.Zero;
        }

        var maxAge = cacheControl.MaxAge ?? _options.DefaultCacheDuration;
        return maxAge > _options.MaxCacheDuration ? _options.MaxCacheDuration : maxAge;
    }

    /// <summary>
    /// The socket connect step of the metadata HTTP client: resolves the host and refuses to connect when
    /// any of its addresses is not public. Checking at connect time defeats DNS rebinding.
    /// </summary>
    public static async ValueTask<Stream> ConnectToPublicAddressAsync(
        SocketsHttpConnectionContext context,
        Func<string, CancellationToken, Task<IPAddress[]>> resolveHost,
        CancellationToken cancellationToken)
    {
        var addresses = await resolveHost(context.DnsEndPoint.Host, cancellationToken);
        if (addresses.Length == 0 || addresses.Any(a => !NetworkAddressPolicy.IsPublic(a)))
        {
            throw new HttpRequestException($"The host {context.DnsEndPoint.Host} resolves to an address that is not public.");
        }

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, cancellationToken);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>The primary handler of the metadata HTTP client: no redirects, no cookies, public addresses only.</summary>
    public static SocketsHttpHandler CreateHandler(Func<string, CancellationToken, Task<IPAddress[]>>? resolveHost = null)
    {
        resolveHost ??= (host, ct) => Dns.GetHostAddressesAsync(host, ct);
        return new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            ConnectCallback = (context, ct) => ConnectToPublicAddressAsync(context, resolveHost, ct),
        };
    }

    /// <summary>Log events of the OAuth area (5000 range, change add-log-export, design D5).</summary>
    private static partial class Log
    {
        /// <summary>The client id is a public address, not a secret; the error names no request value.</summary>
        [LoggerMessage(EventId = 5010, Level = LogLevel.Information,
            Message = "Client metadata document {ClientId} refused: {Error}")]
        public static partial void ClientMetadataDocumentRefused(ILogger logger, string clientId, string? error);

        [LoggerMessage(EventId = 5009, Level = LogLevel.Information, Message = "Client metadata document {ClientId} fetched and accepted")]
        public static partial void ClientMetadataDocumentResolved(ILogger logger, string clientId);
    }
}
