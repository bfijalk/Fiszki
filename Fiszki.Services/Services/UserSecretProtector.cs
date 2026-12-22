using System.Security.Cryptography;
using System.Text;
using Fiszki.Services.Interfaces;

namespace Fiszki.Services.Services;

/// <summary>
/// AES-256-GCM protection of user secrets (design D7). A stored value is the base64 of
/// <c>version (1 byte) | nonce (12 bytes) | ciphertext | tag (16 bytes)</c>. The version and the user id are
/// authenticated as associated data, so a value copied to another user's row, or altered, cannot be read. The
/// version byte leaves room for a second encryption key during a future rotation.
/// </summary>
public sealed class UserSecretProtector : IUserSecretProtector
{
    /// <summary>The length of the encryption key: 256 bits.</summary>
    public const int KeyBytes = 32;

    private const byte Version = 1;
    private const int NonceBytes = 12;
    private const int TagBytes = 16;

    private readonly byte[]? _key;

    /// <param name="key">The 32-byte encryption key, or null when protection is unavailable.</param>
    public UserSecretProtector(byte[]? key)
    {
        if (key is not null && key.Length != KeyBytes)
        {
            throw new ArgumentException($"The encryption key must be {KeyBytes} bytes.", nameof(key));
        }

        _key = key?.ToArray();
    }

    /// <summary>A protector that can neither protect nor read anything.</summary>
    public static UserSecretProtector Unavailable { get; } = new(null);

    public bool IsAvailable => _key is not null;

    public string Protect(Guid userId, string secret)
    {
        ArgumentNullException.ThrowIfNull(secret);
        if (_key is null)
        {
            throw new InvalidOperationException("User secrets cannot be protected: no usable encryption key.");
        }

        var plaintext = Encoding.UTF8.GetBytes(secret);
        var stored = new byte[1 + NonceBytes + plaintext.Length + TagBytes];
        stored[0] = Version;

        var nonce = stored.AsSpan(1, NonceBytes);
        var ciphertext = stored.AsSpan(1 + NonceBytes, plaintext.Length);
        var tag = stored.AsSpan(1 + NonceBytes + plaintext.Length, TagBytes);
        RandomNumberGenerator.Fill(nonce);

        using var aes = new AesGcm(_key, TagBytes);
        aes.Encrypt(nonce, plaintext, ciphertext, tag, AssociatedData(Version, userId));
        CryptographicOperations.ZeroMemory(plaintext);

        return Convert.ToBase64String(stored);
    }

    public bool TryUnprotect(Guid userId, string protectedValue, out string secret)
    {
        secret = string.Empty;
        if (_key is null || string.IsNullOrEmpty(protectedValue))
        {
            return false;
        }

        byte[] stored;
        try
        {
            stored = Convert.FromBase64String(protectedValue);
        }
        catch (FormatException)
        {
            return false;
        }

        if (stored.Length < 1 + NonceBytes + TagBytes || stored[0] != Version)
        {
            return false;
        }

        var ciphertextLength = stored.Length - 1 - NonceBytes - TagBytes;
        var nonce = stored.AsSpan(1, NonceBytes);
        var ciphertext = stored.AsSpan(1 + NonceBytes, ciphertextLength);
        var tag = stored.AsSpan(1 + NonceBytes + ciphertextLength, TagBytes);
        var plaintext = new byte[ciphertextLength];

        try
        {
            using var aes = new AesGcm(_key, TagBytes);
            aes.Decrypt(nonce, ciphertext, tag, plaintext, AssociatedData(stored[0], userId));
        }
        catch (CryptographicException)
        {
            return false;
        }

        secret = Encoding.UTF8.GetString(plaintext);
        CryptographicOperations.ZeroMemory(plaintext);
        return true;
    }

    private static byte[] AssociatedData(byte version, Guid userId)
    {
        var data = new byte[17];
        data[0] = version;
        userId.TryWriteBytes(data.AsSpan(1));
        return data;
    }
}
