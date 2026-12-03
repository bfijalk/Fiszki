using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using Fiszki.OAuth;
using Xunit;

namespace Fiszki.Tests.OAuth;

/// <summary>Production OAuth keys loaded into memory (hotfix after the 2026-12-03 outage).</summary>
public class OAuthKeysTests
{
    private static string Pem(int bits = 2048)
    {
        using var rsa = RSA.Create(bits);
        return rsa.ExportPkcs8PrivateKeyPem();
    }

    private static string EncryptionKey(int bytes = 32) => Convert.ToBase64String(RandomNumberGenerator.GetBytes(bytes));

    [Fact]
    public void RawPem_IsLoaded()
    {
        var (signing, encryption) = OAuthKeys.Load(new OAuthOptions { SigningKey = Pem(), EncryptionKey = EncryptionKey() });

        signing.Rsa.KeySize.Should().Be(2048);
        signing.KeyId.Should().HaveLength(16);
        encryption.Key.Should().HaveCount(32);
    }

    [Fact]
    public void Base64EncodedPem_IsLoaded_WithTheSameKeyIdEveryTime()
    {
        var pem = Pem();
        var options = new OAuthOptions { SigningKey = Convert.ToBase64String(Encoding.UTF8.GetBytes(pem)), EncryptionKey = EncryptionKey() };

        var first = OAuthKeys.Load(options).Signing.KeyId;
        var second = OAuthKeys.Load(new OAuthOptions { SigningKey = pem, EncryptionKey = EncryptionKey() }).Signing.KeyId;

        first.Should().Be(second, "the key id comes from the public key, so it survives restarts");
    }

    [Theory]
    [InlineData(null, "x", "OAuth:SigningKey is not set")]
    [InlineData("", "x", "OAuth:SigningKey is not set")]
    [InlineData("pem", null, "OAuth:EncryptionKey is not set")]
    public void MissingSettings_NameTheSetting(string? signing, string? encryption, string expected)
    {
        var options = new OAuthOptions
        {
            SigningKey = signing == "pem" ? Pem() : signing,
            EncryptionKey = encryption,
        };

        var act = () => OAuthKeys.Load(options);

        act.Should().Throw<InvalidOperationException>().WithMessage(expected + "*");
    }

    [Fact]
    public void PublicKeyOnly_IsRefused()
    {
        using var rsa = RSA.Create(2048);

        var act = () => OAuthKeys.Load(new OAuthOptions { SigningKey = rsa.ExportSubjectPublicKeyInfoPem(), EncryptionKey = EncryptionKey() });

        act.Should().Throw<InvalidOperationException>().WithMessage("OAuth:SigningKey is not a usable RSA private key*");
    }

    [Fact]
    public void ShortRsaKey_IsRefused()
    {
        var act = () => OAuthKeys.Load(new OAuthOptions { SigningKey = Pem(1024), EncryptionKey = EncryptionKey() });

        act.Should().Throw<InvalidOperationException>().WithMessage("*at least 2048 bits*");
    }

    [Theory]
    [InlineData("not base64 !!!", "OAuth:SigningKey is neither PEM nor base64-encoded PEM*")]
    [InlineData("-----BEGIN PRIVATE KEY-----\nAAAA\n-----END PRIVATE KEY-----", "OAuth:SigningKey is not a usable RSA private key*")]
    public void BrokenSigningKey_IsRefused(string signing, string expected)
    {
        var act = () => OAuthKeys.Load(new OAuthOptions { SigningKey = signing, EncryptionKey = EncryptionKey() });

        act.Should().Throw<InvalidOperationException>().WithMessage(expected);
    }

    [Theory]
    [InlineData("not base64 !!!", "OAuth:EncryptionKey is not valid base64*")]
    [InlineData("c2hvcnQ=", "OAuth:EncryptionKey must be 32 bytes*")]
    public void BrokenEncryptionKey_IsRefused(string encryption, string expected)
    {
        var act = () => OAuthKeys.Load(new OAuthOptions { SigningKey = Pem(), EncryptionKey = encryption });

        act.Should().Throw<InvalidOperationException>().WithMessage(expected);
    }

    [Fact]
    public void ErrorMessages_NeverContainKeyMaterial()
    {
        var pem = Pem();
        var corrupted = pem.Replace("MII", "!!!");

        var act = () => OAuthKeys.Load(new OAuthOptions { SigningKey = corrupted, EncryptionKey = EncryptionKey() });

        var message = act.Should().Throw<InvalidOperationException>().Which.Message;
        message.Should().NotContain(corrupted[30..60]);
    }
}
