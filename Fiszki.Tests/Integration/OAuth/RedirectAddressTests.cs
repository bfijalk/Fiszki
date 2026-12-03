using System.Net;
using FluentAssertions;
using Xunit;

namespace Fiszki.Tests.Integration.OAuth;

/// <summary>Spec oauth-authorization, "Redirect address rules", through the authorization endpoint (task 5.3).</summary>
public class RedirectAddressTests : IClassFixture<OAuthWebApplicationFactory>
{
    private readonly OAuthWebApplicationFactory _factory;

    public RedirectAddressTests(OAuthWebApplicationFactory factory) => _factory = factory;

    [Theory]
    [InlineData("http://127.0.0.1:53682/callback")]
    [InlineData("http://localhost:3118/callback")]
    public async Task LoopbackOnAnotherPort_IsAccepted(string redirectUri)
    {
        var clientId = _factory.PublishClient("Desktop tool", redirectUris: new[] { "http://localhost/callback", "http://127.0.0.1/callback" });
        using var browser = _factory.CreateBrowser();

        var response = await browser.GetAsync(new PkceRequest().AuthorizeUrl(clientId, redirectUri));

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.AbsolutePath.Should().Be("/oauth/signin");
    }

    [Fact]
    public async Task PlainHttpToAnotherHost_IsRefusedWithoutRedirect()
    {
        // The document itself declares a plain HTTP address on another host, so the client is refused.
        var clientId = "https://app.example.com/oauth/plain-http.json";
        _factory.Documents[clientId] = (Tests.OAuth.StubHttpMessageHandler.Document(clientId, "A", "http://example.com/callback"), false);
        using var browser = _factory.CreateBrowser();

        var response = await browser.GetAsync(new PkceRequest().AuthorizeUrl(clientId, "http://example.com/callback"));

        ((int)response.StatusCode).Should().BeInRange(400, 499);
        response.Headers.Location.Should().BeNull();
    }

    [Fact]
    public async Task UndeclaredRedirectAddress_IsRefusedWithoutRedirect()
    {
        var clientId = _factory.PublishClient(redirectUris: "https://callback.example.net/oauth");
        using var browser = _factory.CreateBrowser();

        var response = await browser.GetAsync(new PkceRequest().AuthorizeUrl(clientId, "https://evil.example.com/steal"));

        ((int)response.StatusCode).Should().BeInRange(400, 499);
        response.Headers.Location.Should().BeNull();
        (await response.Content.ReadAsStringAsync()).Should().Contain("redirect_uri");
    }

    [Fact]
    public async Task AnotherPortOnAnHttpsAddress_IsRefused()
    {
        var clientId = _factory.PublishClient(redirectUris: "https://callback.example.net/oauth");
        using var browser = _factory.CreateBrowser();

        var response = await browser.GetAsync(new PkceRequest().AuthorizeUrl(clientId, "https://callback.example.net:8443/oauth"));

        ((int)response.StatusCode).Should().BeInRange(400, 499);
        response.Headers.Location.Should().BeNull();
    }
}
