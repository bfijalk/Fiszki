using System.Security.Cryptography;
using Fiszki.Services.Hosting;
using Fiszki.Services.Models.Account;

namespace Fiszki.Services.Services;

/// <summary>Sets up the encryption of the OpenRouter keys users save (design D7).</summary>
public static class UserKeyProtection
{
    /// <summary>
    /// Configured and valid: used. Configured but not usable: unavailable in every environment. Not configured:
    /// a random key for the life of the process in Development or test mode, as the OAuth server does with its
    /// keys; unavailable elsewhere.
    /// </summary>
    public static (UserSecretProtector Protector, UserKeyProtectionStatus Status) Load(
        string? configuredKey, FiszkiServicesHostOptions host)
    {
        const string setting = UserKeyProtectionStatus.SettingName;

        if (string.IsNullOrWhiteSpace(configuredKey))
        {
            return host.IsDevelopment || host.IsTestMode
                ? (new UserSecretProtector(RandomNumberGenerator.GetBytes(UserSecretProtector.KeyBytes)), new UserKeyProtectionStatus(true, null))
                : Unavailable($"{setting} is not set.");
        }

        byte[] key;
        try
        {
            key = Convert.FromBase64String(configuredKey.Trim());
        }
        catch (FormatException)
        {
            return Unavailable($"{setting} is not valid base64.");
        }

        return key.Length == UserSecretProtector.KeyBytes
            ? (new UserSecretProtector(key), new UserKeyProtectionStatus(false, null))
            : Unavailable($"{setting} must be {UserSecretProtector.KeyBytes} bytes (256 bits) encoded in base64.");
    }

    private static (UserSecretProtector, UserKeyProtectionStatus) Unavailable(string problem) =>
        (UserSecretProtector.Unavailable, new UserKeyProtectionStatus(false, problem));
}
