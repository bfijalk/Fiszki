using System.Net;
using FluentAssertions;
using Xunit;

namespace Fiszki.Tests.Integration.OAuth;

/// <summary>Spec oauth-authorization, "Authorization request rate limit" (task 5.4). Own app instance.</summary>
public class AuthorizationRateLimitTests : IClassFixture<OAuthWebApplicationFactory>
{
    private const string Callback = "https://callback.example.net/oauth";
    private readonly OAuthWebApplicationFactory _factory;

    public AuthorizationRateLimitTests(OAuthWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task The31stRequestInAMinute_IsRefusedAndFetchesNoDocument()
    {
        var clientId = _factory.PublishClient(redirectUris: Callback);
        using var browser = _factory.CreateBrowser();
        browser.DefaultRequestHeaders.Add(TestRemoteAddressFilter.Header, "203.0.113.7");

        for (var i = 0; i < 30; i++)
        {
            var allowed = await browser.GetAsync(new PkceRequest().AuthorizeUrl(clientId, Callback));
            allowed.StatusCode.Should().Be(HttpStatusCode.Redirect, $"request {i + 1} is within the limit");
        }

        var fetchesBefore = _factory.DocumentFetches;
        var newClientId = _factory.PublishClient(redirectUris: Callback);

        var refused = await browser.GetAsync(new PkceRequest().AuthorizeUrl(newClientId, Callback));

        refused.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        _factory.DocumentFetches.Should().Be(fetchesBefore, "a refused request must not fetch a metadata document");
    }

    [Fact]
    public async Task AnotherAddress_IsNotAffected()
    {
        var clientId = _factory.PublishClient(redirectUris: Callback);
        using var busy = _factory.CreateBrowser();
        busy.DefaultRequestHeaders.Add(TestRemoteAddressFilter.Header, "198.51.100.9");
        for (var i = 0; i < 31; i++)
        {
            await busy.GetAsync(new PkceRequest().AuthorizeUrl(clientId, Callback));
        }

        using var other = _factory.CreateBrowser();
        other.DefaultRequestHeaders.Add(TestRemoteAddressFilter.Header, "198.51.100.10");
        var response = await other.GetAsync(new PkceRequest().AuthorizeUrl(clientId, Callback));

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
    }
}
