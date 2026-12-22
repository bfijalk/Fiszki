using Fiszki.Services.Models.AiGeneration;

namespace Fiszki.Services.Models.Account;

/// <summary>
/// What the Account page shows about the user's own OpenRouter key (spec account-settings). Never holds the key:
/// only its last four characters.
/// </summary>
/// <param name="ProtectionAvailable">Keys can be saved: the application has a usable encryption key.</param>
/// <param name="HasKey">A readable key is saved.</param>
/// <param name="LastFour">The last four characters of the saved key, when there is one.</param>
/// <param name="Unreadable">A key is saved but can no longer be decrypted.</param>
/// <param name="State">The saved key's state, when there is a readable key.</param>
public sealed record OwnOpenRouterKey(bool ProtectionAvailable, bool HasKey, string? LastFour, bool Unreadable, AiKeyState? State);

/// <summary>The result of saving a key on the Account page (spec account-settings, "A key is checked before it is saved").</summary>
public enum SaveOwnKeyOutcome
{
    /// <summary>Nothing, or only spaces, was entered; nothing is saved.</summary>
    Empty,

    /// <summary>The key is longer than <see cref="OwnOpenRouterKeyRules.MaxLength"/>; nothing is saved.</summary>
    TooLong,

    /// <summary>Keys cannot be saved: no usable encryption key; nothing is saved.</summary>
    ProtectionUnavailable,

    /// <summary>OpenRouter rejected the key; nothing is saved.</summary>
    Rejected,

    /// <summary>Saved; OpenRouter accepted the key.</summary>
    SavedWorking,

    /// <summary>Saved; the key has no credits left.</summary>
    SavedNoCredits,

    /// <summary>Saved; OpenRouter could not be reached to check the key.</summary>
    SavedUnchecked
}

public static class OwnOpenRouterKeyRules
{
    /// <summary>The longest key accepted, after removing spaces around it.</summary>
    public const int MaxLength = 200;
}
