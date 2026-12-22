namespace Fiszki.Services.Interfaces;

/// <summary>
/// Encrypts a secret a user gave the application, such as their OpenRouter API key, so that it can be stored
/// in the database and read back only by the application and only for that user (spec account-settings,
/// "The key is stored encrypted"; design D7).
/// </summary>
public interface IUserSecretProtector
{
    /// <summary>
    /// Whether secrets can be protected and read. False when the encryption key is missing or unusable; then
    /// nothing can be saved and every stored value counts as unreadable.
    /// </summary>
    bool IsAvailable { get; }

    /// <summary>Encrypts <paramref name="secret"/> for <paramref name="userId"/>.</summary>
    /// <exception cref="InvalidOperationException">When <see cref="IsAvailable"/> is false.</exception>
    string Protect(Guid userId, string secret);

    /// <summary>
    /// Decrypts a value stored for <paramref name="userId"/>. Returns false, without throwing, when the value
    /// cannot be read: protection unavailable, another encryption key, another user, changed or malformed data.
    /// </summary>
    bool TryUnprotect(Guid userId, string protectedValue, out string secret);
}
