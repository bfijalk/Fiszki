using System.Security.Cryptography;
using FluentAssertions;
using Fiszki.Database;
using Fiszki.Database.Entities;
using Fiszki.Services.Interfaces;
using Fiszki.Services.Models.Account;
using Fiszki.Services.Models.AiGeneration;
using Fiszki.Services.Services;
using Fiszki.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Fiszki.Tests.Services;

/// <summary>
/// Spec account-settings, "A key is checked before it is saved", "Removing the own key", "Own key section shows the
/// saved key and its state", "A saved key that can no longer be read", "Saving a key needs the encryption key";
/// design D8, D9.
/// </summary>
public class UserOpenRouterKeyServiceTests : IDisposable
{
    private const string Key = "sk-or-v1-0123456789abcdefab12";

    private readonly FiszkiDbContext _db = TestDbContextFactory.CreateInMemoryContext();
    private readonly UserSecretProtector _protector = new(RandomNumberGenerator.GetBytes(32));
    private readonly Mock<IAiGenerationAvailability> _availability = new();
    private readonly ManualTimeProvider _time = new();
    private readonly Guid _userId = Guid.NewGuid();

    public UserOpenRouterKeyServiceTests()
    {
        _db.Users.Add(new User { Id = _userId, Email = "user@example.com", PasswordHash = "x", UpdatedAt = new DateTime(2026, 1, 1) });
        _db.SaveChanges();
        CheckSays(AiKeyState.Available);
    }

    public void Dispose() => _db.Dispose();

    private UserOpenRouterKeyService Service(IUserSecretProtector? protector = null) =>
        new(_db, protector ?? _protector, _availability.Object, _time, NullLogger<UserOpenRouterKeyService>.Instance);

    private void CheckSays(AiKeyState state)
    {
        _availability.Setup(a => a.CheckKeyNowAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(state);
        _availability.Setup(a => a.GetKeyStateAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(state);
    }

    private User StoredUser() => _db.Users.AsNoTracking().Single(u => u.Id == _userId);

    [Theory]
    [InlineData(AiKeyState.Available, SaveOwnKeyOutcome.SavedWorking)]
    [InlineData(AiKeyState.NoCredits, SaveOwnKeyOutcome.SavedNoCredits)]
    [InlineData(AiKeyState.Unknown, SaveOwnKeyOutcome.SavedUnchecked)]
    public async Task AcceptedKeys_AreSavedEncrypted(AiKeyState state, SaveOwnKeyOutcome expected)
    {
        CheckSays(state);

        var outcome = await Service().SaveAsync(_userId, Key);

        outcome.Should().Be(expected);
        var user = StoredUser();
        user.OpenRouterKeyEncrypted.Should().NotBeNull().And.NotContain(Key).And.NotContain("0123456789abcdef");
        _protector.TryUnprotect(_userId, user.OpenRouterKeyEncrypted!, out var stored).Should().BeTrue();
        stored.Should().Be(Key);
        user.OpenRouterKeyLastFour.Should().Be("ab12");
        user.UpdatedAt.Should().Be(_time.GetUtcNow().UtcDateTime);
    }

    [Fact]
    public async Task RejectedKey_IsNotSaved()
    {
        CheckSays(AiKeyState.Rejected);

        var outcome = await Service().SaveAsync(_userId, Key);

        outcome.Should().Be(SaveOwnKeyOutcome.Rejected);
        StoredUser().OpenRouterKeyEncrypted.Should().BeNull();
    }

    [Fact]
    public async Task RejectedKey_KeepsTheEarlierKey()
    {
        await Service().SaveAsync(_userId, Key);
        CheckSays(AiKeyState.Rejected);

        await Service().SaveAsync(_userId, "sk-or-v1-rejected-other");

        StoredUser().OpenRouterKeyLastFour.Should().Be("ab12");
    }

    [Fact]
    public async Task Saving_ReplacesTheEarlierKey()
    {
        await Service().SaveAsync(_userId, Key);

        await Service().SaveAsync(_userId, "sk-or-v1-second-key-cd34");

        _protector.TryUnprotect(_userId, StoredUser().OpenRouterKeyEncrypted!, out var stored).Should().BeTrue();
        stored.Should().Be("sk-or-v1-second-key-cd34");
        StoredUser().OpenRouterKeyLastFour.Should().Be("cd34");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\n\t ")]
    public async Task EmptyValue_IsRefusedWithoutAsking(string? value)
    {
        var outcome = await Service().SaveAsync(_userId, value);

        outcome.Should().Be(SaveOwnKeyOutcome.Empty);
        _availability.Verify(a => a.CheckKeyNowAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SpacesAndLineBreaksAround_AreRemoved()
    {
        await Service().SaveAsync(_userId, " \n" + Key + "\r\n ");

        _availability.Verify(a => a.CheckKeyNowAsync(Key, It.IsAny<CancellationToken>()));
        _protector.TryUnprotect(_userId, StoredUser().OpenRouterKeyEncrypted!, out var stored).Should().BeTrue();
        stored.Should().Be(Key);
    }

    [Fact]
    public async Task LengthLimit_Is200Characters()
    {
        (await Service().SaveAsync(_userId, new string('k', 201))).Should().Be(SaveOwnKeyOutcome.TooLong);
        StoredUser().OpenRouterKeyEncrypted.Should().BeNull();

        (await Service().SaveAsync(_userId, "  " + new string('k', 200) + "  ")).Should().Be(SaveOwnKeyOutcome.SavedWorking);
    }

    [Fact]
    public async Task WithoutProtection_NothingIsSaved()
    {
        var outcome = await Service(UserSecretProtector.Unavailable).SaveAsync(_userId, Key);

        outcome.Should().Be(SaveOwnKeyOutcome.ProtectionUnavailable);
        StoredUser().OpenRouterKeyEncrypted.Should().BeNull();
        _availability.Verify(a => a.CheckKeyNowAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Remove_DeletesTheKey()
    {
        await Service().SaveAsync(_userId, Key);
        _time.Advance(TimeSpan.FromMinutes(5));

        await Service().RemoveAsync(_userId);

        var user = StoredUser();
        user.OpenRouterKeyEncrypted.Should().BeNull();
        user.OpenRouterKeyLastFour.Should().BeNull();
        user.UpdatedAt.Should().Be(_time.GetUtcNow().UtcDateTime);
    }

    [Fact]
    public async Task Get_WithoutKey()
    {
        (await Service().GetAsync(_userId)).Should().Be(new OwnOpenRouterKey(true, false, null, false, null));
    }

    [Fact]
    public async Task Get_WithSavedKey_ShowsLastFourAndState()
    {
        await Service().SaveAsync(_userId, Key);
        CheckSays(AiKeyState.NoCredits);

        (await Service().GetAsync(_userId)).Should().Be(new OwnOpenRouterKey(true, true, "ab12", false, AiKeyState.NoCredits));
    }

    [Fact]
    public async Task Get_WithKeyThatCannotBeRead_SaysSo()
    {
        await Service(new UserSecretProtector(RandomNumberGenerator.GetBytes(32))).SaveAsync(_userId, Key);

        (await Service().GetAsync(_userId)).Should().Be(new OwnOpenRouterKey(true, false, null, true, null));
    }

    [Fact]
    public async Task Get_WithoutProtection_ShowsNoKey()
    {
        await Service().SaveAsync(_userId, Key);

        (await Service(UserSecretProtector.Unavailable).GetAsync(_userId)).Should().Be(new OwnOpenRouterKey(false, false, null, false, null));
    }
}
