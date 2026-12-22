using System.Security.Cryptography;
using FluentAssertions;
using Fiszki.Services.Services;
using Xunit;

namespace Fiszki.Tests.Services;

/// <summary>Spec account-settings, "The key is stored encrypted"; design D7.</summary>
public class UserSecretProtectorTests
{
    private const string Secret = "sk-or-v1-0123456789abcdef0123456789abcdef";
    private static readonly Guid UserId = Guid.NewGuid();

    private static UserSecretProtector NewProtector() => new(RandomNumberGenerator.GetBytes(UserSecretProtector.KeyBytes));

    [Fact]
    public void RoundTrip_ReturnsTheSecret()
    {
        var protector = NewProtector();

        var stored = protector.Protect(UserId, Secret);

        protector.TryUnprotect(UserId, stored, out var secret).Should().BeTrue();
        secret.Should().Be(Secret);
    }

    [Fact]
    public void StoredValue_DoesNotRevealTheSecret()
    {
        var stored = NewProtector().Protect(UserId, Secret);

        stored.Should().NotContain(Secret).And.NotContain("0123456789abcdef");
        Convert.FromBase64String(stored).Should().NotContainInOrder(System.Text.Encoding.UTF8.GetBytes(Secret));
    }

    [Fact]
    public void ProtectingTwice_GivesDifferentValues()
    {
        var protector = NewProtector();

        protector.Protect(UserId, Secret).Should().NotBe(protector.Protect(UserId, Secret), "each value has its own nonce");
    }

    [Fact]
    public void AnotherUser_CannotReadTheValue()
    {
        var protector = NewProtector();
        var stored = protector.Protect(UserId, Secret);

        protector.TryUnprotect(Guid.NewGuid(), stored, out var secret).Should().BeFalse();
        secret.Should().BeEmpty();
    }

    [Fact]
    public void AnotherEncryptionKey_CannotReadTheValue()
    {
        var stored = NewProtector().Protect(UserId, Secret);

        NewProtector().TryUnprotect(UserId, stored, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData(0)]   // version
    [InlineData(5)]   // nonce
    [InlineData(20)]  // ciphertext
    [InlineData(-1)]  // tag
    public void ChangedValue_CannotBeRead(int position)
    {
        var protector = NewProtector();
        var bytes = Convert.FromBase64String(protector.Protect(UserId, Secret));
        var index = position >= 0 ? position : bytes.Length + position;
        bytes[index] ^= 0x01;

        protector.TryUnprotect(UserId, Convert.ToBase64String(bytes), out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("not base64 at all!")]
    [InlineData("AQID")]
    public void MalformedValue_CannotBeRead(string value)
    {
        NewProtector().TryUnprotect(UserId, value, out _).Should().BeFalse();
    }

    [Fact]
    public void UnknownVersion_CannotBeRead()
    {
        var protector = NewProtector();
        var bytes = Convert.FromBase64String(protector.Protect(UserId, Secret));
        bytes[0] = 2;

        protector.TryUnprotect(UserId, Convert.ToBase64String(bytes), out _).Should().BeFalse();
    }

    [Fact]
    public void Unavailable_CannotProtectOrRead()
    {
        var stored = NewProtector().Protect(UserId, Secret);

        UserSecretProtector.Unavailable.IsAvailable.Should().BeFalse();
        UserSecretProtector.Unavailable.TryUnprotect(UserId, stored, out _).Should().BeFalse();
        var protect = () => UserSecretProtector.Unavailable.Protect(UserId, Secret);
        protect.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void KeyOfTheWrongLength_IsRefused()
    {
        var create = () => new UserSecretProtector(new byte[16]);

        create.Should().Throw<ArgumentException>();
    }
}
