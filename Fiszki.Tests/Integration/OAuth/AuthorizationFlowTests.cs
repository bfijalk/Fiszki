using System.Net;
using FluentAssertions;
using Fiszki.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Fiszki.Tests.Integration.OAuth;

/// <summary>
/// Spec oauth-authorization: "Authorization code with PKCE", "Supported scopes", "Access token audience",
/// "Consent page", "Warning for loopback-only clients" and "Remembered consent" (tasks 6.2 and 6.3).
/// </summary>
public class AuthorizationFlowTests : IClassFixture<OAuthWebApplicationFactory>
{
    private const string Callback = "https://callback.example.net/oauth";
    private readonly OAuthWebApplicationFactory _factory;

    public AuthorizationFlowTests(OAuthWebApplicationFactory factory) => _factory = factory;

    private string NewClient(string name = "Example Assistant") => _factory.PublishClient(name, redirectUris: Callback);

    [Fact]
    public async Task NoCodeChallenge_IsRefusedWithoutACode()
    {
        using var flow = new OAuthFlow(_factory);

        var response = await flow.Browser.GetAsync(new PkceRequest().AuthorizeUrl(NewClient(), Callback, includeChallenge: false));

        OAuthFlow.CodeFrom(response).Should().BeNull();
        (await OAuthFlow.ErrorOfAsync(response)).Should().Be("invalid_request");
    }

    [Fact]
    public async Task PlainMethod_IsRefusedWithoutACode()
    {
        using var flow = new OAuthFlow(_factory);

        var response = await flow.Browser.GetAsync(new PkceRequest().AuthorizeUrl(NewClient(), Callback, challengeMethod: "plain"));

        OAuthFlow.CodeFrom(response).Should().BeNull();
        (await OAuthFlow.ErrorOfAsync(response)).Should().Be("invalid_request");
    }

    [Fact]
    public async Task UnknownScope_IsRefusedWithInvalidScope()
    {
        using var flow = new OAuthFlow(_factory);

        var response = await flow.Browser.GetAsync(new PkceRequest().AuthorizeUrl(NewClient(), Callback, scope: "flashcards:write"));

        (await OAuthFlow.ErrorOfAsync(response)).Should().Be("invalid_scope");
    }

    [Fact]
    public async Task OpenIdScope_IsNotSupported()
    {
        using var flow = new OAuthFlow(_factory);

        var response = await flow.Browser.GetAsync(new PkceRequest().AuthorizeUrl(NewClient(), Callback, scope: "openid leaderboard:read"));

        (await OAuthFlow.ErrorOfAsync(response)).Should().Be("invalid_scope");
    }

    [Fact]
    public async Task UnknownResource_IsRefusedWithInvalidTarget()
    {
        using var flow = new OAuthFlow(_factory);

        var response = await flow.Browser.GetAsync(new PkceRequest().AuthorizeUrl(NewClient(), Callback, resource: "https://other.example.com/mcp"));

        (await OAuthFlow.ErrorOfAsync(response)).Should().Be("invalid_target");
    }

    [Fact]
    public async Task SignedIn_WithoutConsent_GoesToTheConsentPage()
    {
        using var flow = new OAuthFlow(_factory);

        var response = await flow.AuthorizeAsync(new PkceRequest().AuthorizeUrl(NewClient(), Callback));

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        OAuthFlow.PathOf(response).Should().Be("/oauth/consent");
    }

    [Fact]
    public async Task ConsentPage_NamesTheAppPublisherReturnHostScopesAndDataSharing()
    {
        var clientId = NewClient("Example Assistant");
        using var flow = new OAuthFlow(_factory);

        var html = await flow.ConsentPageAsync(await flow.AuthorizeAsync(new PkceRequest().AuthorizeUrl(clientId, Callback,
            scope: "leaderboard:read flashcards:read offline_access")));

        html.Should().Contain("data-testid=\"oauth-consent-app-name\">Example Assistant<");
        html.Should().Contain("Not verified by Fiszki");
        html.Should().Contain("data-testid=\"oauth-consent-publisher\">app.example.com<");
        html.Should().Contain("data-testid=\"oauth-consent-return-host\">callback.example.net<");
        html.Should().Contain("Read the leaderboard").And.Contain("Read your flashcards").And.Contain("Stay connected");
        html.Should().Contain("data-testid=\"oauth-consent-data-statement\"");
        html.Should().NotContain("oauth-consent-loopback-warning");
    }

    [Fact]
    public async Task LoopbackOnlyClient_GetsTheWarning()
    {
        var clientId = _factory.PublishClient("Desktop tool", redirectUris: new[] { "http://localhost/callback", "http://127.0.0.1/callback" });
        using var flow = new OAuthFlow(_factory);

        var html = await flow.ConsentPageAsync(await flow.AuthorizeAsync(new PkceRequest().AuthorizeUrl(clientId, "http://127.0.0.1:41000/callback")));

        html.Should().Contain("oauth-consent-loopback-warning");
    }

    [Fact]
    public async Task Allow_SendsACodeToTheApp()
    {
        using var flow = new OAuthFlow(_factory);

        var response = await flow.DecideAsync(await flow.AuthorizeAsync(new PkceRequest().AuthorizeUrl(NewClient(), Callback, state: "s-123")), "allow");

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.GetLeftPart(UriPartial.Path).Should().Be(Callback);
        OAuthFlow.CodeFrom(response).Should().NotBeNullOrEmpty();
        response.Headers.Location.Query.Should().Contain("state=s-123");
    }

    [Fact]
    public async Task Deny_SendsAccessDeniedAndStoresNothing()
    {
        var clientId = NewClient();
        using var flow = new OAuthFlow(_factory);

        var response = await flow.DecideAsync(await flow.AuthorizeAsync(new PkceRequest().AuthorizeUrl(clientId, Callback)), "deny");

        response.Headers.Location!.GetLeftPart(UriPartial.Path).Should().Be(Callback);
        OAuthFlow.ErrorFrom(response).Should().Be("access_denied");
        OAuthFlow.CodeFrom(response).Should().BeNull();
        (await AuthorizationCountAsync(clientId)).Should().Be(0);
    }

    [Fact]
    public async Task ConsentWithoutAntiforgeryToken_IsRejected()
    {
        using var flow = new OAuthFlow(_factory);
        var authorizeUrl = new PkceRequest().AuthorizeUrl(NewClient(), Callback);
        await flow.AuthorizeAsync(authorizeUrl);
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(authorizeUrl[authorizeUrl.IndexOf('?')..]);
        var fields = query.Select(p => KeyValuePair.Create(p.Key, p.Value.ToString())).ToList();
        fields.Add(KeyValuePair.Create("consent", "allow"));

        var response = await flow.Browser.PostAsync("/connect/authorize", new FormUrlEncodedContent(fields));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        OAuthFlow.CodeFrom(response).Should().BeNull();
    }

    [Fact]
    public async Task RememberedConsent_SameOrFewerScopes_SkipTheConsentPage()
    {
        var clientId = NewClient();
        using var flow = new OAuthFlow(_factory);
        await flow.GetCodeAsync(new PkceRequest().AuthorizeUrl(clientId, Callback, scope: "leaderboard:read flashcards:read"));

        var again = await flow.AuthorizeAsync(new PkceRequest().AuthorizeUrl(clientId, Callback, scope: "leaderboard:read"));

        OAuthFlow.CodeFrom(again).Should().NotBeNullOrEmpty("the earlier consent covers the scope");
    }

    [Fact]
    public async Task RememberedConsent_NewScope_AsksAgain()
    {
        var clientId = NewClient();
        using var flow = new OAuthFlow(_factory);
        await flow.GetCodeAsync(new PkceRequest().AuthorizeUrl(clientId, Callback, scope: "leaderboard:read"));

        var again = await flow.AuthorizeAsync(new PkceRequest().AuthorizeUrl(clientId, Callback, scope: "leaderboard:read flashcards:read"));

        OAuthFlow.PathOf(again).Should().Be("/oauth/consent");
    }

    [Fact]
    public async Task RememberedConsent_StillRequiresSignIn()
    {
        var clientId = NewClient();
        using (var first = new OAuthFlow(_factory))
        {
            await first.GetCodeAsync(new PkceRequest().AuthorizeUrl(clientId, Callback));
        }

        using var newBrowser = new OAuthFlow(_factory);
        var response = await newBrowser.Browser.GetAsync(new PkceRequest().AuthorizeUrl(clientId, Callback));

        OAuthFlow.PathOf(response).Should().Be("/oauth/signin");
    }

    private async Task<int> AuthorizationCountAsync(string clientId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FiszkiDbContext>();
        return await db.Set<OpenIddict.EntityFrameworkCore.Models.OpenIddictEntityFrameworkCoreAuthorization>()
            .CountAsync(a => a.Application!.ClientId == clientId);
    }
}
