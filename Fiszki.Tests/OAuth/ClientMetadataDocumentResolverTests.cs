using System.Net;
using System.Text;
using FluentAssertions;
using Fiszki.OAuth.ClientMetadata;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Fiszki.Tests.OAuth;

/// <summary>
/// Spec oauth-authorization, "Clients identified by a metadata document" and "Safe fetching of metadata
/// documents"; design D5.
/// </summary>
public class ClientMetadataDocumentResolverTests
{
    private const string ClientId = "https://app.example.com/oauth/client.json";

    private static ClientMetadataDocumentResolver Resolver(HttpMessageHandler handler, ClientMetadataFetchOptions? options = null) =>
        new(new StubHttpClientFactory(handler), new MemoryCache(new MemoryCacheOptions()),
            options ?? new ClientMetadataFetchOptions(), NullLogger<ClientMetadataDocumentResolver>.Instance);

    private static StubHttpMessageHandler Serving(string json) =>
        StubHttpMessageHandler.ServingDocuments(new Dictionary<string, string> { [ClientId] = json });

    [Fact]
    public async Task ValidDocument_IsAccepted()
    {
        var resolver = Resolver(Serving(StubHttpMessageHandler.Document(ClientId, "Example Assistant", "https://callback.example.net/oauth")));

        var result = await resolver.ResolveAsync(ClientId, CancellationToken.None);

        result.Succeeded.Should().BeTrue(result.Error);
        result.Document!.ClientName.Should().Be("Example Assistant");
        result.Document.RedirectUris.Should().Equal("https://callback.example.net/oauth");
        result.Document.Publisher.Should().Be("app.example.com");
    }

    [Fact]
    public async Task MismatchedClientId_IsRefused()
    {
        var resolver = Resolver(Serving(StubHttpMessageHandler.Document("https://other.example.com/client.json")));

        var result = await resolver.ResolveAsync(ClientId, CancellationToken.None);

        result.Succeeded.Should().BeFalse();
        result.Error.Should().Contain("client_id");
    }

    [Theory]
    [InlineData("""{"client_id":"https://app.example.com/oauth/client.json","redirect_uris":["https://a.example.com/cb"]}""")]
    [InlineData("""{"client_id":"https://app.example.com/oauth/client.json","client_name":"   ","redirect_uris":["https://a.example.com/cb"]}""")]
    public async Task MissingName_IsRefused(string json)
    {
        var result = await Resolver(Serving(json)).ResolveAsync(ClientId, CancellationToken.None);

        result.Succeeded.Should().BeFalse();
        result.Error.Should().Contain("client_name");
    }

    [Fact]
    public async Task TooLongName_IsRefused()
    {
        var result = await Resolver(Serving(StubHttpMessageHandler.Document(ClientId, new string('x', 101))))
            .ResolveAsync(ClientId, CancellationToken.None);

        result.Succeeded.Should().BeFalse();
    }

    [Theory]
    [InlineData("""{"client_id":"https://app.example.com/oauth/client.json","client_name":"A"}""")]
    [InlineData("""{"client_id":"https://app.example.com/oauth/client.json","client_name":"A","redirect_uris":[]}""")]
    public async Task MissingRedirectAddresses_AreRefused(string json)
    {
        var result = await Resolver(Serving(json)).ResolveAsync(ClientId, CancellationToken.None);

        result.Succeeded.Should().BeFalse();
        result.Error.Should().Contain("redirect_uris");
    }

    [Fact]
    public async Task PlainHttpRedirectToAnotherHost_IsRefused()
    {
        var result = await Resolver(Serving(StubHttpMessageHandler.Document(ClientId, "A", "http://example.com/callback")))
            .ResolveAsync(ClientId, CancellationToken.None);

        result.Succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task LoopbackRedirects_AreAccepted()
    {
        var result = await Resolver(Serving(StubHttpMessageHandler.Document(ClientId, "Desktop tool",
                "http://localhost/callback", "http://127.0.0.1/callback", "http://[::1]:8080/cb")))
            .ResolveAsync(ClientId, CancellationToken.None);

        result.Succeeded.Should().BeTrue(result.Error);
    }

    [Fact]
    public async Task HostResolvingToAPrivateAddress_IsNeverConnected()
    {
        var connectAttempted = false;
        var handler = ClientMetadataDocumentResolver.CreateHandler((_, _) =>
        {
            connectAttempted = true; // the resolver ran; a refusal must follow without any socket
            return Task.FromResult(new[] { IPAddress.Parse("10.0.0.5") });
        });

        var result = await Resolver(handler).ResolveAsync(ClientId, CancellationToken.None);

        connectAttempted.Should().BeTrue("the host name is looked up at connect time");
        result.Succeeded.Should().BeFalse();
        result.Error.Should().Contain("not public");
    }

    [Fact]
    public async Task HostWithOnePrivateAddressAmongPublicOnes_IsRefused()
    {
        var handler = ClientMetadataDocumentResolver.CreateHandler((_, _) =>
            Task.FromResult(new[] { IPAddress.Parse("93.184.215.14"), IPAddress.Parse("127.0.0.1") }));

        var result = await Resolver(handler).ResolveAsync(ClientId, CancellationToken.None);

        result.Succeeded.Should().BeFalse();
        result.Error.Should().Contain("not public");
    }

    [Fact]
    public async Task RedirectResponse_IsNotFollowed()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Found);
            response.Headers.Location = new Uri("https://elsewhere.example.com/client.json");
            return Task.FromResult(response);
        });

        var result = await Resolver(handler).ResolveAsync(ClientId, CancellationToken.None);

        result.Succeeded.Should().BeFalse();
        handler.Calls.Should().Be(1);
    }

    [Fact]
    public async Task BodyOver5KB_IsRefused_WhenTheLengthIsDeclared()
    {
        var big = StubHttpMessageHandler.Document(ClientId) + new string(' ', 6 * 1024);
        var result = await Resolver(Serving(big)).ResolveAsync(ClientId, CancellationToken.None);

        result.Succeeded.Should().BeFalse();
        result.Error.Should().Contain("too large");
    }

    [Fact]
    public async Task BodyOver5KB_IsRefused_WhenStreamedWithoutALength()
    {
        var big = Encoding.UTF8.GetBytes(StubHttpMessageHandler.Document(ClientId) + new string(' ', 6 * 1024));
        var handler = new StubHttpMessageHandler((_, _) =>
        {
            var content = new StreamContent(new MemoryStream(big));
            content.Headers.ContentLength = null;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        });

        var result = await Resolver(handler).ResolveAsync(ClientId, CancellationToken.None);

        result.Succeeded.Should().BeFalse();
        result.Error.Should().Contain("too large");
    }

    [Fact]
    public async Task SlowServer_TimesOut()
    {
        var handler = new StubHttpMessageHandler(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(10), ct);
            return StubHttpMessageHandler.Json(StubHttpMessageHandler.Document(ClientId));
        });

        var result = await Resolver(handler, new ClientMetadataFetchOptions { Timeout = TimeSpan.FromMilliseconds(100) })
            .ResolveAsync(ClientId, CancellationToken.None);

        result.Succeeded.Should().BeFalse();
        result.Error.Should().Contain("timed out");
    }

    [Fact]
    public async Task DocumentIsCached()
    {
        var handler = Serving(StubHttpMessageHandler.Document(ClientId));
        var resolver = Resolver(handler);

        await resolver.ResolveAsync(ClientId, CancellationToken.None);
        var second = await resolver.ResolveAsync(ClientId, CancellationToken.None);

        second.Succeeded.Should().BeTrue();
        handler.Calls.Should().Be(1);
    }

    [Fact]
    public async Task NoStoreDocument_IsFetchedAgain()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
        {
            var response = StubHttpMessageHandler.Json(StubHttpMessageHandler.Document(ClientId));
            response.Headers.CacheControl = new() { NoStore = true };
            return Task.FromResult(response);
        });
        var resolver = Resolver(handler);

        await resolver.ResolveAsync(ClientId, CancellationToken.None);
        await resolver.ResolveAsync(ClientId, CancellationToken.None);

        handler.Calls.Should().Be(2);
    }

    [Fact]
    public async Task FailureIsCachedBriefly()
    {
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)));
        var resolver = Resolver(handler);

        await resolver.ResolveAsync(ClientId, CancellationToken.None);
        await resolver.ResolveAsync(ClientId, CancellationToken.None);

        handler.Calls.Should().Be(1);
    }

    [Theory]
    [InlineData("https://app.example.com/oauth/client.json", true)]
    [InlineData("https://vscode.dev/oauth/client-metadata.json", true)]
    [InlineData("https://app.example.com/", false)]           // no path
    [InlineData("https://app.example.com", false)]            // no path
    [InlineData("http://app.example.com/client.json", false)] // not HTTPS
    [InlineData("https://user:pw@app.example.com/c.json", false)]
    [InlineData("https://app.example.com/c.json#frag", false)]
    [InlineData("https://app.example.com/a/../c.json", false)]
    [InlineData("some-app", false)]
    public void ClientIdForm(string clientId, bool expected) =>
        ClientMetadataDocumentResolver.IsMetadataDocumentClientId(clientId).Should().Be(expected);

    [Fact]
    public void TooLongClientId_IsNotAMetadataDocumentAddress() =>
        ClientMetadataDocumentResolver.IsMetadataDocumentClientId("https://app.example.com/" + new string('a', 400))
            .Should().BeFalse();
}
