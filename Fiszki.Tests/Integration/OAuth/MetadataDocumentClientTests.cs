using System.Net;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace Fiszki.Tests.Integration.OAuth;

/// <summary>
/// Spec oauth-authorization, "Clients identified by a metadata document" and "Pre-registered clients",
/// through the real endpoints (task 5.2).
/// </summary>
public class MetadataDocumentClientTests : IClassFixture<OAuthWebApplicationFactory>
{
    private const string Callback = "https://callback.example.net/oauth";
    private readonly OAuthWebApplicationFactory _factory;

    public MetadataDocumentClientTests(OAuthWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task ValidDocument_LeadsToTheSignInPage()
    {
        var clientId = _factory.PublishClient(redirectUris: Callback);
        using var browser = _factory.CreateBrowser();

        var response = await browser.GetAsync(new PkceRequest().AuthorizeUrl(clientId, Callback));

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.AbsolutePath.Should().Be("/oauth/signin");
    }

    [Fact]
    public async Task MismatchedDocument_GivesAnErrorPageWithoutRedirect()
    {
        var clientId = "https://app.example.com/oauth/mismatch.json";
        _factory.Documents[clientId] = (Tests.OAuth.StubHttpMessageHandler.Document("https://other.example.com/c.json", "A", Callback), false);
        using var browser = _factory.CreateBrowser();

        var response = await browser.GetAsync(new PkceRequest().AuthorizeUrl(clientId, Callback));

        ((int)response.StatusCode).Should().BeInRange(400, 499);
        response.Headers.Location.Should().BeNull();
        (await response.Content.ReadAsStringAsync()).Should().Contain("invalid_client");
    }

    [Fact]
    public async Task UnknownPlainClientId_GivesAnErrorPageWithoutRedirect()
    {
        using var browser = _factory.CreateBrowser();

        var response = await browser.GetAsync(new PkceRequest().AuthorizeUrl("some-app", Callback));

        ((int)response.StatusCode).Should().BeInRange(400, 499);
        response.Headers.Location.Should().BeNull();
    }

    [Fact]
    public async Task PreRegisteredClient_LeadsToTheSignInPage()
    {
        using var browser = _factory.CreateBrowser();

        var response = await browser.GetAsync(new PkceRequest().AuthorizeUrl(
            OAuthWebApplicationFactory.PreRegisteredClientId, OAuthWebApplicationFactory.PreRegisteredRedirectUri));

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.AbsolutePath.Should().Be("/oauth/signin");
    }

    [Fact]
    public async Task TokenRequestFromADocumentClient_PassesClientValidation()
    {
        var clientId = _factory.PublishClient(redirectUris: Callback);
        using var browser = _factory.CreateBrowser();

        var response = await browser.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = clientId,
            ["code"] = "not-a-real-code",
            ["code_verifier"] = new PkceRequest().Verifier,
            ["redirect_uri"] = Callback,
        }));

        // The client is known now; only the made-up code is wrong.
        (await ErrorOf(response)).Should().Be("invalid_grant");
    }

    [Fact]
    public async Task TokenRequestFromABrokenDocumentClient_IsAnInvalidClient()
    {
        using var browser = _factory.CreateBrowser();

        var response = await browser.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = "https://app.example.com/oauth/does-not-exist.json",
            ["code"] = "not-a-real-code",
            ["code_verifier"] = new PkceRequest().Verifier,
            ["redirect_uri"] = Callback,
        }));

        (await ErrorOf(response)).Should().Be("invalid_client");
    }

    [Fact]
    public async Task ChangedDocument_UpdatesTheRedirectAddresses()
    {
        const string oldCallback = "https://old.example.net/cb";
        const string newCallback = "https://new.example.net/cb";
        var clientId = _factory.PublishClient(noStore: true, redirectUris: oldCallback);
        using var browser = _factory.CreateBrowser();
        (await browser.GetAsync(new PkceRequest().AuthorizeUrl(clientId, oldCallback))).StatusCode.Should().Be(HttpStatusCode.Redirect);

        _factory.Documents[clientId] = (Tests.OAuth.StubHttpMessageHandler.Document(clientId, "Example Assistant", newCallback), true);

        (await browser.GetAsync(new PkceRequest().AuthorizeUrl(clientId, newCallback))).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var stale = await browser.GetAsync(new PkceRequest().AuthorizeUrl(clientId, oldCallback));
        ((int)stale.StatusCode).Should().BeInRange(400, 499);
        stale.Headers.Location.Should().BeNull();
    }

    private static async Task<string?> ErrorOf(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("error").GetString();
    }
}
