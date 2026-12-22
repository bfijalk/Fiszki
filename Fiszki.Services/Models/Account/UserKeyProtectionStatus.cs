namespace Fiszki.Services.Models.Account;

/// <summary>
/// How the encryption of saved OpenRouter keys was set up at startup (design D7): whether its key is temporary
/// and, when protection is unavailable, why. The website logs it once at startup (design D11). The problem text
/// never contains the configured value.
/// </summary>
public sealed record UserKeyProtectionStatus(bool IsTemporary, string? Problem)
{
    /// <summary>The configuration key of the encryption key.</summary>
    public const string SettingName = "OpenRouter:UserKeyEncryptionKey";
}
