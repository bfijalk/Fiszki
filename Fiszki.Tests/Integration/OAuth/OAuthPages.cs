using System.Net;
using System.Text.RegularExpressions;
using Fiszki.Database;
using Fiszki.Database.Entities;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;

namespace Fiszki.Tests.Integration.OAuth;

/// <summary>Drives the static OAuth pages like a browser: reads the antiforgery token and posts the form.</summary>
public static partial class OAuthPages
{
    /// <summary>Seeded in test mode by TestDataSeeder.</summary>
    public const string SeededEmail = "test@example.com";
    public const string SeededPassword = "password123";

    public static string SignInUrl(string returnUrl) =>
        QueryHelpers.AddQueryString("/oauth/signin", "ReturnUrl", returnUrl);

    /// <summary>Loads the sign-in page and posts the credentials. The response is not followed.</summary>
    public static async Task<HttpResponseMessage> SignInAsync(HttpClient browser, string returnUrl, string email, string password)
    {
        var url = SignInUrl(returnUrl);
        var token = await AntiforgeryTokenAsync(browser, url);
        return await browser.PostAsync(url, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["_handler"] = "oauth-signin",
            ["__RequestVerificationToken"] = token,
            ["Input.Email"] = email,
            ["Input.Password"] = password,
        }));
    }

    public static async Task<string> AntiforgeryTokenAsync(HttpClient browser, string url)
    {
        var html = await browser.GetStringAsync(url);
        var match = AntiforgeryInput().Match(html);
        if (!match.Success)
        {
            throw new InvalidOperationException("No antiforgery token on " + url);
        }
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    /// <summary>Adds an active or inactive user with the given password and returns its email.</summary>
    public static async Task<(Guid Id, string Email)> AddUserAsync(IServiceProvider services, string password, bool isActive = true, UserRole role = UserRole.Basic)
    {
        var email = $"oauth-{Guid.NewGuid():N}@example.com";
        var id = Guid.NewGuid();
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FiszkiDbContext>();
        db.Users.Add(new User
        {
            Id = id,
            Email = email,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password, workFactor: 4),
            IsActive = isActive,
            Role = role,
        });
        await db.SaveChangesAsync();
        return (id, email);
    }

    [GeneratedRegex("<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex AntiforgeryInput();
}
