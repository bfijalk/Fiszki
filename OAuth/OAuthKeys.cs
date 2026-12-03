using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace Fiszki.OAuth;

/// <summary>Whether the OAuth server has usable keys; when it has not, only OAuth is switched off.</summary>
public sealed record OAuthKeyStatus(bool Available, string? Problem)
{
    public static readonly OAuthKeyStatus Ok = new(true, null);
}

/// <summary>
/// Loads the production OAuth keys straight into memory: an RSA private key in PEM for signing and a
/// 256-bit symmetric key for encrypting codes and refresh tokens. Nothing goes through a certificate store
/// or a user profile, which Windows App Service on the Free plan does not provide (importing a PFX failed
/// there with "The system cannot find the file specified" on 2026-12-03).
/// </summary>
public static class OAuthKeys
{
    public const int EncryptionKeyBytes = 32;
    public const int MinimumRsaKeySize = 2048;

    /// <summary>
    /// Returns the signing and encryption keys, or throws <see cref="InvalidOperationException"/> with a
    /// message that names the setting and never contains key material.
    /// </summary>
    public static (RsaSecurityKey Signing, SymmetricSecurityKey Encryption) Load(OAuthOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(options.SigningKey))
        {
            throw new InvalidOperationException("OAuth:SigningKey is not set.");
        }
        if (string.IsNullOrWhiteSpace(options.EncryptionKey))
        {
            throw new InvalidOperationException("OAuth:EncryptionKey is not set.");
        }

        return (LoadSigningKey(options.SigningKey), LoadEncryptionKey(options.EncryptionKey));
    }

    private static RsaSecurityKey LoadSigningKey(string value)
    {
        var rsa = RSA.Create();
        try
        {
            rsa.ImportFromPem(ReadPem(value));
            if (rsa.KeySize < MinimumRsaKeySize)
            {
                throw new InvalidOperationException($"OAuth:SigningKey must be an RSA key of at least {MinimumRsaKeySize} bits.");
            }

            // Proves there is a private key and that this host can use it, before any token is issued.
            rsa.SignData(new byte[] { 1 }, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        }
        catch (Exception ex) when (ex is ArgumentException or CryptographicException)
        {
            rsa.Dispose();
            throw new InvalidOperationException(
                "OAuth:SigningKey is not a usable RSA private key in PEM format (" + ex.GetType().Name + ").", ex);
        }
        catch
        {
            rsa.Dispose();
            throw;
        }

        // A stable key id derived from the public key, so the published key set stays the same across restarts.
        var keyId = Base64UrlEncoder.Encode(SHA256.HashData(rsa.ExportSubjectPublicKeyInfo()))[..16];
        return new RsaSecurityKey(rsa) { KeyId = keyId };
    }

    private static SymmetricSecurityKey LoadEncryptionKey(string value)
    {
        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(value.Trim());
        }
        catch (FormatException ex)
        {
            throw new InvalidOperationException("OAuth:EncryptionKey is not valid base64.", ex);
        }

        if (bytes.Length != EncryptionKeyBytes)
        {
            throw new InvalidOperationException($"OAuth:EncryptionKey must be {EncryptionKeyBytes} bytes (256 bits) encoded in base64.");
        }

        return new SymmetricSecurityKey(bytes);
    }

    /// <summary>Accepts the PEM text itself or the PEM text encoded in base64 (one line, easier in app settings).</summary>
    private static string ReadPem(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.StartsWith("-----BEGIN", StringComparison.Ordinal))
        {
            return trimmed;
        }

        try
        {
            return Encoding.UTF8.GetString(Convert.FromBase64String(trimmed));
        }
        catch (FormatException ex)
        {
            throw new InvalidOperationException("OAuth:SigningKey is neither PEM nor base64-encoded PEM.", ex);
        }
    }
}
