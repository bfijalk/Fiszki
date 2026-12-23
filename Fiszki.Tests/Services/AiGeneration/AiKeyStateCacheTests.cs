using System.Security.Cryptography;
using FluentAssertions;
using Fiszki.Database;
using Fiszki.Database.Entities;
using Fiszki.Services.Interfaces.OpenRouter;
using Fiszki.Services.Models.AiGeneration;
using Fiszki.Services.Models.OpenRouter;
using Fiszki.Services.Services;
using Fiszki.Services.Services.AiGeneration;
using Fiszki.Tests.Helpers;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace Fiszki.Tests.Services.AiGeneration;

/// <summary>
/// Spec ai-generation-availability, "Key state is remembered for a limited time" and "Generation results update the
/// key state"; design D4.
/// </summary>
public class AiKeyStateCacheTests : IDisposable
{
    private const string AppKey = "sk-or-v1-app-key-0002";

    private readonly FiszkiDbContext _db = TestDbContextFactory.CreateInMemoryContext();
    private readonly UserSecretProtector _protector = new(RandomNumberGenerator.GetBytes(32));
    private readonly Mock<IOpenRouterChatService> _openRouter = new();
    private readonly ManualTimeProvider _time = new();
    private readonly AiKeyStateCache _cache;
    private readonly Guid _userId = Guid.NewGuid();
    private KeyCheckResult _answer = new(KeyCheckOutcome.Accepted);

    public AiKeyStateCacheTests()
    {
        _cache = new AiKeyStateCache(_time);
        _db.Users.Add(new User { Id = _userId, Email = "user@example.com", PasswordHash = "x" });
        _db.SaveChanges();
        _openRouter.Setup(o => o.CheckKeyAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _answer);
    }

    public void Dispose() => _db.Dispose();

    /// <summary>A new scoped service per page view, sharing the singleton cache, as in the website.</summary>
    private AiGenerationAvailability PageView(string appKey = AppKey) => new(
        _db, _protector, _openRouter.Object, _cache, _time, Options.Create(new OpenRouterOptions { ApiKey = appKey }),
        Microsoft.Extensions.Logging.Abstractions.NullLogger<AiGenerationAvailability>.Instance);

    private int Checks(string key) =>
        _openRouter.Invocations.Count(i => i.Method.Name == nameof(IOpenRouterChatService.CheckKeyAsync) && (string)i.Arguments[0] == key);

    [Fact]
    public async Task TwoPageViewsInARow_AskOpenRouterOnce()
    {
        await PageView().GetAsync(_userId);
        await PageView().GetAsync(_userId);

        Checks(AppKey).Should().Be(1);
    }

    [Fact]
    public async Task ApplicationKey_IsCheckedOnceForEveryUser()
    {
        var otherUser = Guid.NewGuid();
        _db.Users.Add(new User { Id = otherUser, Email = "other@example.com", PasswordHash = "x" });
        await _db.SaveChangesAsync();

        await PageView().GetAsync(_userId);
        await PageView().GetAsync(otherUser);

        Checks(AppKey).Should().Be(1);
    }

    [Theory]
    [InlineData(KeyCheckOutcome.Accepted)]
    [InlineData(KeyCheckOutcome.Unauthorized)]
    [InlineData(KeyCheckOutcome.PaymentRequired)]
    public async Task DefiniteState_IsKeptForTenMinutes(KeyCheckOutcome outcome)
    {
        _answer = new KeyCheckResult(outcome);
        await PageView().GetAsync(_userId);

        _time.Advance(TimeSpan.FromMinutes(9.9));
        await PageView().GetAsync(_userId);
        Checks(AppKey).Should().Be(1);

        _time.Advance(TimeSpan.FromMinutes(0.2));
        await PageView().GetAsync(_userId);
        Checks(AppKey).Should().Be(2);
    }

    [Fact]
    public async Task UnknownState_IsCheckedAgainAfterOneMinute()
    {
        _answer = KeyCheckResult.Unknown;
        await PageView().GetAsync(_userId);

        _time.Advance(TimeSpan.FromSeconds(59));
        await PageView().GetAsync(_userId);
        Checks(AppKey).Should().Be(1);

        _time.Advance(TimeSpan.FromSeconds(2));
        _answer = new KeyCheckResult(KeyCheckOutcome.Accepted);
        var availability = await PageView().GetAsync(_userId);
        Checks(AppKey).Should().Be(2);
        availability.State.Should().Be(AiKeyState.Available);
    }

    [Fact]
    public async Task ReplacedOwnKey_TakesEffectOnTheNextPageView()
    {
        var user = _db.Users.Single(u => u.Id == _userId);
        user.OpenRouterKeyEncrypted = _protector.Protect(_userId, "sk-or-v1-rejected-old");
        await _db.SaveChangesAsync();
        _openRouter.Setup(o => o.CheckKeyAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string key, CancellationToken _) =>
                new KeyCheckResult(key.Contains("old") ? KeyCheckOutcome.Unauthorized : KeyCheckOutcome.Accepted));
        (await PageView().GetAsync(_userId)).State.Should().Be(AiKeyState.Rejected);

        user.OpenRouterKeyEncrypted = _protector.Protect(_userId, "sk-or-v1-working-new");
        await _db.SaveChangesAsync();

        (await PageView().GetAsync(_userId)).State.Should().Be(AiKeyState.Available);
    }

    [Theory]
    [InlineData(AiCallRefusal.Unauthorized, AiKeyState.Rejected)]
    [InlineData(AiCallRefusal.PaymentRequired, AiKeyState.NoCredits)]
    public async Task RefusedGeneration_OverwritesTheState(AiCallRefusal refusal, AiKeyState expected)
    {
        (await PageView().GetAsync(_userId)).State.Should().Be(AiKeyState.Available);

        PageView().Report(AppKey, refusal);

        (await PageView().GetAsync(_userId)).State.Should().Be(expected);
        Checks(AppKey).Should().Be(1, "the reported state is remembered, not checked again");
    }

    [Fact]
    public async Task ForbiddenGeneration_ForgetsTheState_AndChecksAgain()
    {
        (await PageView().GetAsync(_userId)).State.Should().Be(AiKeyState.Available);

        PageView().Report(AppKey, AiCallRefusal.Forbidden);
        var availability = await PageView().GetAsync(_userId);

        availability.State.Should().Be(AiKeyState.Available, "a moderation block does not reject the key");
        Checks(AppKey).Should().Be(2);
    }

    [Fact]
    public async Task CheckKeyNow_IgnoresAndReplacesTheRememberedState()
    {
        await PageView().GetAsync(_userId);
        _answer = new KeyCheckResult(KeyCheckOutcome.Unauthorized);

        (await PageView().CheckKeyNowAsync(AppKey)).Should().Be(AiKeyState.Rejected);
        (await PageView().GetAsync(_userId)).State.Should().Be(AiKeyState.Rejected);
        Checks(AppKey).Should().Be(2);
    }
}
