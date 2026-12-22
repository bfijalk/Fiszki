using System.Security.Cryptography;
using FluentAssertions;
using Fiszki.Services.Hosting;
using Fiszki.Services.Services;
using Xunit;

namespace Fiszki.Tests.Services;

/// <summary>
/// Spec account-settings, "Saving a key needs the encryption key" and "Temporary encryption key in Development and
/// test mode"; design D7.
/// </summary>
public class UserKeyProtectionTests
{
    private static readonly FiszkiServicesHostOptions Production = new();
    private static readonly FiszkiServicesHostOptions Development = new(IsDevelopment: true);
    private static readonly FiszkiServicesHostOptions TestMode = new(IsTestMode: true);

    [Fact]
    public void ValidConfiguredKey_IsUsed()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var userId = Guid.NewGuid();

        var (protector, status) = UserKeyProtection.Load(Convert.ToBase64String(key), Production);

        status.Should().Be(new Fiszki.Services.Models.Account.UserKeyProtectionStatus(false, null));
        protector.IsAvailable.Should().BeTrue();
        new UserSecretProtector(key).TryUnprotect(userId, protector.Protect(userId, "secret"), out var secret)
            .Should().BeTrue("the configured key, not a random one, protects the value");
        secret.Should().Be("secret");
    }

    [Theory]
    [InlineData("not base64 !")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAA==")] // 16 bytes
    public void UnusableConfiguredKey_IsUnavailableEvenInDevelopment(string configured)
    {
        foreach (var host in new[] { Production, Development, TestMode })
        {
            var (protector, status) = UserKeyProtection.Load(configured, host);

            protector.IsAvailable.Should().BeFalse();
            status.Problem.Should().Contain("OpenRouter:UserKeyEncryptionKey").And.NotContain(configured);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void MissingKey_InProduction_IsUnavailable(string? configured)
    {
        var (protector, status) = UserKeyProtection.Load(configured, Production);

        protector.IsAvailable.Should().BeFalse();
        status.IsTemporary.Should().BeFalse();
        status.Problem.Should().Be("OpenRouter:UserKeyEncryptionKey is not set.");
    }

    [Fact]
    public void MissingKey_InDevelopmentOrTestMode_UsesATemporaryKey()
    {
        foreach (var host in new[] { Development, TestMode })
        {
            var (protector, status) = UserKeyProtection.Load(null, host);

            protector.IsAvailable.Should().BeTrue();
            status.IsTemporary.Should().BeTrue();
            status.Problem.Should().BeNull();
        }

        var userId = Guid.NewGuid();
        var (first, _) = UserKeyProtection.Load(null, Development);
        var (afterRestart, _) = UserKeyProtection.Load(null, Development);
        afterRestart.TryUnprotect(userId, first.Protect(userId, "secret"), out _)
            .Should().BeFalse("a value saved with a temporary key cannot be read after a restart");
    }
}
