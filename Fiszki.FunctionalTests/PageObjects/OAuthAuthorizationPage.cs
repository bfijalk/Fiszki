using System.Security.Cryptography;
using System.Text;
using Microsoft.Playwright;

namespace Fiszki.FunctionalTests.PageObjects;

/// <summary>
/// Plays the part of an MCP host connecting to Fiszki with the pre-registered test client
/// (appsettings.Development.json and appsettings.Test.json), and drives the sign-in and consent pages.
/// Nothing listens on the client's loopback callback: the request to it is observed, and the browser's
/// failed navigation afterwards does not matter. (Playwright routes do not intercept redirect targets.)
/// </summary>
public class OAuthAuthorizationPage : BasePage
{
    public const string ClientId = "fiszki-test-client";
    public const string ClientName = "Fiszki test client";
    public const string RedirectUri = "http://127.0.0.1/callback";

    public OAuthAuthorizationPage(IPage page, string baseUrl) : base(page, baseUrl) { }

    public IPage PageInstance => Page;

    public string CodeVerifier { get; } = Base64Url(RandomNumberGenerator.GetBytes(32));
    public string State { get; } = Guid.NewGuid().ToString("N");

    /// <summary>The address the client was sent back to, once it was.</summary>
    public Uri? Callback { get; private set; }

    public async Task StartAuthorizationAsync(string scope = "leaderboard:read flashcards:read")
    {
        Page.Request += (_, request) =>
        {
            if (request.Url.StartsWith(RedirectUri, StringComparison.Ordinal))
            {
                Callback = new Uri(request.Url);
            }
        };

        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(CodeVerifier)));
        var query = string.Join("&", new Dictionary<string, string>
        {
            ["client_id"] = ClientId,
            ["redirect_uri"] = RedirectUri,
            ["response_type"] = "code",
            ["scope"] = scope,
            ["state"] = State,
            ["code_challenge"] = challenge,
            ["code_challenge_method"] = "S256",
        }.Select(p => $"{p.Key}={Uri.EscapeDataString(p.Value)}"));

        await Page.GotoAsync($"{BaseUrl}/connect/authorize?{query}");
    }

    public ILocator SignInButton => Page.GetByTestId("oauth-signin-button");
    public ILocator ConsentAppName => Page.GetByTestId("oauth-consent-app-name");

    public async Task SignInAsync(string email, string password)
    {
        await Page.GetByTestId("oauth-email-input").FillAsync(email);
        await Page.GetByTestId("oauth-password-input").FillAsync(password);
        await SignInButton.ClickAsync();
    }

    public async Task AllowAsync()
    {
        await Page.RunAndWaitForRequestAsync(
            () => Page.GetByTestId("oauth-consent-allow").ClickAsync(),
            request => request.Url.StartsWith(RedirectUri, StringComparison.Ordinal));
    }

    public string? CallbackParameter(string name)
    {
        if (Callback is null) return null;
        return Callback.Query.TrimStart('?').Split('&')
            .Select(p => p.Split('=', 2))
            .Where(p => p[0] == name)
            .Select(p => Uri.UnescapeDataString(p.Length > 1 ? p[1] : string.Empty))
            .FirstOrDefault();
    }

    /// <summary>Exchanges the received code as the client would, from outside the browser.</summary>
    public async Task<HttpResponseMessage> ExchangeCodeAsync()
    {
        using var http = new HttpClient();
        return await http.PostAsync($"{BaseUrl}/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = ClientId,
            ["code"] = CallbackParameter("code") ?? string.Empty,
            ["code_verifier"] = CodeVerifier,
            ["redirect_uri"] = RedirectUri,
        }));
    }

    /// <summary>The refresh token the client got when it was connected, if it asked for one.</summary>
    public string? RefreshToken { get; private set; }

    /// <summary>The whole connection as an MCP host would make it: sign-in, Allow, code exchange.</summary>
    public async Task ConnectAsync(string email, string password)
    {
        await StartAuthorizationAsync("leaderboard:read flashcards:read offline_access");
        await SignInButton.WaitForAsync(new() { State = WaitForSelectorState.Visible });
        await SignInAsync(email, password);
        await Page.GetByTestId("oauth-consent-allow").WaitForAsync(new() { State = WaitForSelectorState.Visible });
        await AllowAsync();

        var response = await ExchangeCodeAsync();
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException("The code exchange failed: " + body);
        }
        using var json = System.Text.Json.JsonDocument.Parse(body);
        RefreshToken = json.RootElement.GetProperty("refresh_token").GetString();
    }

    /// <summary>Uses the stored refresh token as the client would.</summary>
    public async Task<HttpResponseMessage> RefreshAsync()
    {
        using var http = new HttpClient();
        return await http.PostAsync($"{BaseUrl}/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = ClientId,
            ["refresh_token"] = RefreshToken ?? string.Empty,
        }));
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
