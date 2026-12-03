using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Fiszki.OAuth.ClientMetadata;
using Fiszki.Tests.OAuth;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;

namespace Fiszki.Tests.Integration.OAuth;

/// <summary>
/// The web app with client metadata documents served from memory instead of the network.
/// </summary>
public class OAuthWebApplicationFactory : FiszkiWebApplicationFactory
{
    public const string PreRegisteredClientId = "fiszki-test-client";
    public const string PreRegisteredRedirectUri = "http://127.0.0.1/callback";

    /// <summary>Documents by address. Documents marked no-store are fetched again on every request.</summary>
    public ConcurrentDictionary<string, (string Json, bool NoStore)> Documents { get; } = new();

    public int DocumentFetches => _fetches;
    private int _fetches;

    /// <summary>Publishes a valid document at a fresh address and returns that address.</summary>
    public string PublishClient(string name = "Example Assistant", bool noStore = false, params string[] redirectUris)
    {
        var clientId = $"https://app.example.com/oauth/{Guid.NewGuid():N}.json";
        Documents[clientId] = (StubHttpMessageHandler.Document(clientId, name, redirectUris), noStore);
        return clientId;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services => services.AddSingleton<IStartupFilter, TestRemoteAddressFilter>());
        builder.ConfigureTestServices(services =>
            services.AddHttpClient(ClientMetadataDocumentResolver.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(() => new StubHttpMessageHandler((request, _) =>
                {
                    Interlocked.Increment(ref _fetches);
                    if (!Documents.TryGetValue(request.RequestUri!.ToString(), out var document))
                    {
                        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
                    }

                    var response = StubHttpMessageHandler.Json(document.Json);
                    if (document.NoStore)
                    {
                        response.Headers.CacheControl = new() { NoStore = true };
                    }
                    return Task.FromResult(response);
                })));
    }

    public HttpClient CreateBrowser() =>
        CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true,
        });
}

/// <summary>
/// TestServer requests have no client address. This gives each request a random one, so the per-address
/// rate limit does not mix tests, unless the test names one in the <see cref="Header"/> header.
/// </summary>
public sealed class TestRemoteAddressFilter : IStartupFilter
{
    public const string Header = "X-Test-Remote-Address";

    public Action<Microsoft.AspNetCore.Builder.IApplicationBuilder> Configure(Action<Microsoft.AspNetCore.Builder.IApplicationBuilder> next) =>
        app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                context.Connection.RemoteIpAddress = context.Request.Headers.TryGetValue(Header, out var value)
                    ? IPAddress.Parse(value.ToString())
                    : new IPAddress(RandomNumberGenerator.GetBytes(4));
                return nextMiddleware(context);
            });
            next(app);
        };
}

/// <summary>Builds OAuth requests with PKCE.</summary>
public sealed class PkceRequest
{
    public string Verifier { get; } = Base64Url(RandomNumberGenerator.GetBytes(32));
    public string Challenge => Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(Verifier)));

    public string AuthorizeUrl(
        string clientId,
        string redirectUri,
        string scope = "leaderboard:read flashcards:read",
        string? resource = FiszkiWebApplicationFactory.McpResource,
        string? challengeMethod = "S256",
        bool includeChallenge = true,
        string state = "xyz")
    {
        var query = new Dictionary<string, string?>
        {
            ["client_id"] = clientId,
            ["redirect_uri"] = redirectUri,
            ["response_type"] = "code",
            ["scope"] = scope,
            ["state"] = state,
        };
        if (includeChallenge)
        {
            query["code_challenge"] = Challenge;
            query["code_challenge_method"] = challengeMethod;
        }
        if (resource is not null)
        {
            query["resource"] = resource;
        }
        return QueryHelpers.AddQueryString("/connect/authorize", query);
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
