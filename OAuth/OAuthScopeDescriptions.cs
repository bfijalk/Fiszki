using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Fiszki.OAuth;

/// <summary>Each scope in plain words, for the consent and Connected apps pages.</summary>
public static class OAuthScopeDescriptions
{
    public static string Describe(string scope) => scope switch
    {
        OAuthScopes.LeaderboardRead => "Read the leaderboard (positions, points and masked emails)",
        OAuthScopes.FlashcardsRead => "Read your flashcards",
        Scopes.OfflineAccess => "Stay connected for up to 30 days without signing in again",
        _ => scope,
    };
}
