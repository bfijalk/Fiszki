using FluentAssertions;
using Fiszki.Services.Services;
using Xunit;

namespace Fiszki.Tests.Services;

public class EmailMaskerTests
{
    [Theory]
    [InlineData("jan.kowalski@example.com", "ja***@example.com")]
    [InlineData("abc@x.pl", "ab***@x.pl")]
    public void Mask_KeepsFirstTwoCharactersAndDomain(string email, string expected)
    {
        EmailMasker.Mask(email).Should().Be(expected);
    }

    [Fact]
    public void Mask_TwoCharacterLocalPart_KeepsOnlyOneCharacter()
    {
        EmailMasker.Mask("ab@x.pl").Should().Be("a***@x.pl");
    }

    [Fact]
    public void Mask_OneCharacterLocalPart_ShowsNoLocalCharacters()
    {
        EmailMasker.Mask("a@x.pl").Should().Be("***@x.pl");
    }

    [Theory]
    [InlineData("")]
    public void Mask_EmptyInput_ReturnsMaskOnly(string email)
    {
        EmailMasker.Mask(email).Should().Be("***");
    }

    [Fact]
    public void Mask_NeverContainsFullLocalPart()
    {
        EmailMasker.Mask("jan.kowalski@example.com").Should().NotContain("kowalski");
    }

    // Spec observability, "How users are identified in logs" (change add-log-export, design D6).

    [Theory]
    [InlineData("jan.kowalski@example.com", "ja***@example.com")]
    [InlineData("ab@x.pl", "a***@x.pl")]
    [InlineData("a@x.pl", "***@x.pl")]
    [InlineData("first.last@mail.example.co.uk", "fi***@mail.example.co.uk")]
    public void MaskForLog_WellFormedAddress_IsMaskedAsOnTheLeaderboard(string email, string expected)
    {
        EmailMasker.MaskForLog(email).Should().Be(expected).And.Be(EmailMasker.Mask(email));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("no-at-sign.example.com")]
    [InlineData("two@at@example.com")]
    [InlineData("@example.com")]
    [InlineData("user@")]
    [InlineData("user@localhost")]
    [InlineData("user@.example.com")]
    [InlineData("user@example.")]
    [InlineData("user name@example.com")]
    [InlineData("user@exa mple.com")]
    [InlineData("user\t@example.com")]
    public void MaskForLog_ValueThatIsNotAnAddress_GivesTheConstant(string? value)
    {
        EmailMasker.MaskForLog(value).Should().Be(EmailMasker.NotAnEmail);
    }

    [Theory]
    [InlineData("Sup3rSecret!Passw0rd")]
    [InlineData("hunter2")]
    [InlineData("correct horse battery staple")]
    public void MaskForLog_PasswordTypedIntoTheEmailField_RevealsNoneOfItsCharacters(string password)
    {
        var logged = EmailMasker.MaskForLog(password);

        logged.Should().Be(EmailMasker.NotAnEmail);
        logged.Should().NotContain(password[..2]);
    }

    [Fact]
    public void MaskForLog_NeverContainsTheFullAddress()
    {
        EmailMasker.MaskForLog("jan.kowalski@example.com").Should().NotContain("jan.kowalski@example.com");
    }
}
