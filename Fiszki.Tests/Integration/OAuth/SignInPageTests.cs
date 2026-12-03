using System.Net;
using FluentAssertions;
using Xunit;

namespace Fiszki.Tests.Integration.OAuth;

/// <summary>Spec oauth-authorization, "Sign-in during authorization" (task 6.1).</summary>
public class SignInPageTests : IClassFixture<OAuthWebApplicationFactory>
{
    private const string Callback = "https://callback.example.net/oauth";
    private readonly OAuthWebApplicationFactory _factory;

    public SignInPageTests(OAuthWebApplicationFactory factory) => _factory = factory;

    private string ReturnUrl() => new PkceRequest().AuthorizeUrl(_factory.PublishClient(redirectUris: Callback), Callback);

    [Fact]
    public async Task CorrectCredentials_ContinueTheAuthorization_WithA10MinuteCookie()
    {
        var returnUrl = ReturnUrl();
        using var browser = _factory.CreateBrowser();

        var response = await OAuthPages.SignInAsync(browser, returnUrl, OAuthPages.SeededEmail, OAuthPages.SeededPassword);

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        var location = response.Headers.Location!;
        location.AbsolutePath.Should().Be("/connect/authorize");
        Uri.UnescapeDataString(location.Query).Should().Be(Uri.UnescapeDataString(returnUrl[returnUrl.IndexOf('?')..]));

        var cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("Fiszki.OAuthSignIn="));
        cookie.Should().Contain("httponly").And.Contain("samesite=lax");
        var expires = DateTimeOffset.Parse(cookie.Split(';').Select(p => p.Trim())
            .Single(p => p.StartsWith("expires=", StringComparison.OrdinalIgnoreCase))["expires=".Length..]);
        (expires - DateTimeOffset.UtcNow).Should().BeCloseTo(TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task WrongPasswordAndUnknownEmail_GetTheSameMessage()
    {
        using var browser = _factory.CreateBrowser();

        var wrongPassword = await OAuthPages.SignInAsync(browser, ReturnUrl(), OAuthPages.SeededEmail, "not-the-password");
        var unknownEmail = await OAuthPages.SignInAsync(browser, ReturnUrl(), $"nobody-{Guid.NewGuid():N}@example.com", "whatever1");

        wrongPassword.StatusCode.Should().Be(HttpStatusCode.OK);
        unknownEmail.StatusCode.Should().Be(HttpStatusCode.OK);
        var first = await wrongPassword.Content.ReadAsStringAsync();
        var second = await unknownEmail.Content.ReadAsStringAsync();
        first.Should().Contain("data-testid=\"oauth-signin-error-alert\">Invalid credentials<");
        second.Should().Contain("data-testid=\"oauth-signin-error-alert\">Invalid credentials<");
        wrongPassword.Headers.Contains("Set-Cookie").Should().BeFalse("a failed sign-in sets no sign-in cookie");
    }

    [Fact]
    public async Task InactiveAccount_IsRefused()
    {
        var (_, email) = await OAuthPages.AddUserAsync(_factory.Services, "Secret123", isActive: false);
        using var browser = _factory.CreateBrowser();

        var response = await OAuthPages.SignInAsync(browser, ReturnUrl(), email, "Secret123");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Contain("Invalid credentials");
        response.Headers.TryGetValues("Set-Cookie", out var cookies);
        (cookies ?? Array.Empty<string>()).Should().NotContain(c => c.StartsWith("Fiszki.OAuthSignIn="));
    }

    [Theory]
    [InlineData("https://evil.example.com/")]
    [InlineData("//evil.example.com/connect/authorize?x=1")]
    [InlineData("/flashcards")]
    public async Task AReturnAddressOutsideTheAuthorizationEndpoint_IsNotOffered(string returnUrl)
    {
        using var browser = _factory.CreateBrowser();

        var html = await browser.GetStringAsync(OAuthPages.SignInUrl(returnUrl));

        html.Should().Contain("oauth-signin-invalid-request").And.NotContain("oauth-signin-button");
    }
}
