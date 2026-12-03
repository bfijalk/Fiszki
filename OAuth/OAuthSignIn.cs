using Microsoft.AspNetCore.Authentication;

namespace Fiszki.OAuth;

/// <summary>
/// The cookie that carries a user from the OAuth sign-in page to the authorization endpoint (design D3).
/// It is not the default scheme, so the web app's own login and page protection are unaffected.
/// </summary>
public static class OAuthSignIn
{
    public const string Scheme = "FiszkiOAuth";
    public const string SignInPath = "/oauth/signin";
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    public static AuthenticationBuilder AddOAuthSignInCookie(this AuthenticationBuilder authentication, bool allowInsecureCookie) =>
        authentication.AddCookie(Scheme, options =>
        {
            options.LoginPath = SignInPath;
            options.Cookie.Name = "Fiszki.OAuthSignIn";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            // Plain HTTP only in Development and Test; everywhere else the cookie is Secure.
            options.Cookie.SecurePolicy = allowInsecureCookie ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
            options.ExpireTimeSpan = Lifetime;
            options.SlidingExpiration = false;
        });
}
