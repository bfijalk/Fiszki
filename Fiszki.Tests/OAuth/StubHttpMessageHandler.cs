using System.Net;
using System.Text;

namespace Fiszki.Tests.OAuth;

/// <summary>Answers HTTP requests from a function, and counts them.</summary>
public sealed class StubHttpMessageHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _respond;

    public StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) =>
        _respond = respond;

    public int Calls { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls++;
        return _respond(request, cancellationToken);
    }

    /// <summary>Serves the given JSON bodies by URL; unknown URLs get 404.</summary>
    public static StubHttpMessageHandler ServingDocuments(IDictionary<string, string> documents) =>
        new((request, _) => Task.FromResult(
            documents.TryGetValue(request.RequestUri!.ToString(), out var json)
                ? Json(json)
                : new HttpResponseMessage(HttpStatusCode.NotFound)));

    public static HttpResponseMessage Json(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    /// <summary>A valid metadata document for the given address.</summary>
    public static string Document(string clientId, string name = "Example Assistant", params string[] redirectUris)
    {
        var uris = redirectUris.Length == 0 ? new[] { "https://callback.example.net/oauth" } : redirectUris;
        return System.Text.Json.JsonSerializer.Serialize(new
        {
            client_id = clientId,
            client_name = name,
            redirect_uris = uris,
            token_endpoint_auth_method = "none",
        });
    }
}

/// <summary>An <see cref="IHttpClientFactory"/> that always uses one handler.</summary>
public sealed class StubHttpClientFactory : IHttpClientFactory
{
    private readonly HttpMessageHandler _handler;

    public StubHttpClientFactory(HttpMessageHandler handler) => _handler = handler;

    public HttpClient CreateClient(string name) => new(_handler, disposeHandler: false);
}
