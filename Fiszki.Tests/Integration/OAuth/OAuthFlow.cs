using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.AspNetCore.WebUtilities;

namespace Fiszki.Tests.Integration.OAuth;

/// <summary>
/// Walks the authorization code flow like a browser and an MCP host would: authorize, sign in, consent,
/// code, token. Each instance is one browser with its own cookies.
/// </summary>
public sealed partial class OAuthFlow : IDisposable
{
    public OAuthFlow(OAuthWebApplicationFactory factory) => Browser = factory.CreateBrowser();

    public HttpClient Browser { get; }

    public void Dispose() => Browser.Dispose();

    /// <summary>
    /// Requests the authorization; when the sign-in page is asked for, signs in and requests it again.
    /// Returns the answer after sign-in: a redirect to the consent page or straight to the client.
    /// </summary>
    public async Task<HttpResponseMessage> AuthorizeAsync(string authorizeUrl, string email = OAuthPages.SeededEmail, string password = OAuthPages.SeededPassword)
    {
        var response = await Browser.GetAsync(authorizeUrl);
        if (response.StatusCode == HttpStatusCode.Redirect && PathOf(response) == "/oauth/signin")
        {
            var signIn = await OAuthPages.SignInAsync(Browser, authorizeUrl, email, password);
            signIn.StatusCode.Should().Be(HttpStatusCode.Redirect, "the sign-in should succeed");
            response = await Browser.GetAsync(authorizeUrl);
        }
        return response;
    }

    /// <summary>Loads the consent page the response points to.</summary>
    public async Task<string> ConsentPageAsync(HttpResponseMessage redirectToConsent)
    {
        redirectToConsent.StatusCode.Should().Be(HttpStatusCode.Redirect);
        PathOf(redirectToConsent).Should().Be("/oauth/consent");
        return await Browser.GetStringAsync(redirectToConsent.Headers.Location!.OriginalString);
    }

    /// <summary>Submits the consent form with Allow or Deny, as the page's form would.</summary>
    public async Task<HttpResponseMessage> DecideAsync(HttpResponseMessage redirectToConsent, string decision)
    {
        var html = await ConsentPageAsync(redirectToConsent);
        var fields = HiddenInput().Matches(html)
            .Select(m => KeyValuePair.Create(WebUtility.HtmlDecode(m.Groups[1].Value), WebUtility.HtmlDecode(m.Groups[2].Value)))
            .ToList();
        fields.Add(KeyValuePair.Create("consent", decision));
        return await Browser.PostAsync("/connect/authorize", new FormUrlEncodedContent(fields));
    }

    /// <summary>The whole flow with Allow; returns the code sent to the client.</summary>
    public async Task<string> GetCodeAsync(string authorizeUrl, string email = OAuthPages.SeededEmail, string password = OAuthPages.SeededPassword)
    {
        var response = await AuthorizeAsync(authorizeUrl, email, password);
        if (PathOf(response) == "/oauth/consent")
        {
            response = await DecideAsync(response, "allow");
        }
        return CodeFrom(response) ?? throw new InvalidOperationException("No code; response: " + response.Headers.Location);
    }

    public async Task<HttpResponseMessage> TokenAsync(IDictionary<string, string> form) =>
        await Browser.PostAsync("/connect/token", new FormUrlEncodedContent(form));

    public Task<HttpResponseMessage> ExchangeCodeAsync(string clientId, string code, string verifier, string redirectUri) =>
        TokenAsync(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = clientId,
            ["code"] = code,
            ["code_verifier"] = verifier,
            ["redirect_uri"] = redirectUri,
        });

    public Task<HttpResponseMessage> RefreshAsync(string clientId, string refreshToken) =>
        TokenAsync(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = clientId,
            ["refresh_token"] = refreshToken,
        });

    public static string? CodeFrom(HttpResponseMessage response) => QueryValue(response, "code");

    public static string? ErrorFrom(HttpResponseMessage response) => QueryValue(response, "error");

    /// <summary>
    /// The OAuth error of an authorization response: from the redirect to the client, or from Fiszki's own
    /// error page when the redirect address was not validated yet (OpenIddict never redirects then).
    /// </summary>
    public static async Task<string?> ErrorOfAsync(HttpResponseMessage response)
    {
        var redirected = ErrorFrom(response);
        if (redirected is not null)
        {
            return redirected;
        }

        var body = await response.Content.ReadAsStringAsync();
        var line = body.Split('\n').FirstOrDefault(l => l.StartsWith("error:", StringComparison.Ordinal));
        return line?["error:".Length..].Trim();
    }

    /// <summary>The path of a redirect, whether the Location is absolute or relative.</summary>
    public static string? PathOf(HttpResponseMessage response)
    {
        var location = response.Headers.Location;
        if (location is null) return null;
        return location.IsAbsoluteUri ? location.AbsolutePath : location.OriginalString.Split('?')[0];
    }

    public static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    /// <summary>The payload of a JWT, read without validating it.</summary>
    public static JsonElement JwtPayload(string jwt)
    {
        var payload = jwt.Split('.')[1].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
        return JsonDocument.Parse(Convert.FromBase64String(payload)).RootElement.Clone();
    }

    private static string? QueryValue(HttpResponseMessage response, string name)
    {
        var location = response.Headers.Location;
        if (response.StatusCode != HttpStatusCode.Redirect || location is null || !location.IsAbsoluteUri)
        {
            return null;
        }
        return QueryHelpers.ParseQuery(location.Query).TryGetValue(name, out var value) ? value.ToString() : null;
    }

    [GeneratedRegex("<input[^>]*type=\"hidden\"[^>]*name=\"([^\"]+)\"[^>]*value=\"([^\"]*)\"")]
    private static partial Regex HiddenInput();
}
