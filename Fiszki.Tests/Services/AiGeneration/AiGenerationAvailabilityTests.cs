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
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace Fiszki.Tests.Services.AiGeneration;

/// <summary>
/// Spec ai-generation-availability, "Key used for a user", "States of a key", "OpenRouter cannot be reached";
/// design D3, D4.
/// </summary>
public class AiGenerationAvailabilityTests : IDisposable
{
    private const string OwnKey = "sk-or-v1-own-key-0001";
    private const string AppKey = "sk-or-v1-app-key-0002";

    private readonly FiszkiDbContext _db = TestDbContextFactory.CreateInMemoryContext();
    private readonly UserSecretProtector _protector = new(RandomNumberGenerator.GetBytes(32));
    private readonly Mock<IOpenRouterChatService> _openRouter = new();
    private readonly ManualTimeProvider _time = new();
    private readonly Guid _userId = Guid.NewGuid();
    private readonly FakeLogCollector _logs = new();

    public AiGenerationAvailabilityTests()
    {
        _db.Users.Add(new User { Id = _userId, Email = "user@example.com", PasswordHash = "x" });
        _db.SaveChanges();
        AnswerKeyCheck(_ => new KeyCheckResult(KeyCheckOutcome.Accepted));
    }

    public void Dispose() => _db.Dispose();

    private AiGenerationAvailability Service(string appKey = "", AiKeyStateCache? cache = null) => new(
        _db, _protector, _openRouter.Object, cache ?? new AiKeyStateCache(_time), _time,
        Options.Create(new OpenRouterOptions { ApiKey = appKey }), new FakeLogger<AiGenerationAvailability>(_logs));

    private void SaveOwnKey(string key, UserSecretProtector? protector = null)
    {
        var user = _db.Users.Single(u => u.Id == _userId);
        user.OpenRouterKeyEncrypted = (protector ?? _protector).Protect(_userId, key);
        user.OpenRouterKeyLastFour = key[^4..];
        _db.SaveChanges();
    }

    private void AnswerKeyCheck(Func<string, KeyCheckResult> answer) =>
        _openRouter.Setup(o => o.CheckKeyAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string key, CancellationToken _) => answer(key));

    [Fact]
    public async Task OwnKey_IsUsedBeforeTheApplicationKey()
    {
        SaveOwnKey(OwnKey);

        var resolved = await Service(AppKey).ResolveKeyAsync(_userId);

        resolved.Should().Be(new ResolvedAiKey(OwnKey, AiKeySource.User, false));
    }

    [Fact]
    public async Task WithoutOwnKey_TheApplicationKeyIsUsed()
    {
        var resolved = await Service(AppKey).ResolveKeyAsync(_userId);

        resolved.Should().Be(new ResolvedAiKey(AppKey, AiKeySource.Application, false));
    }

    [Fact]
    public async Task NoKeyAtAll_IsNotConfigured_WithoutAskingOpenRouter()
    {
        var availability = await Service().GetAsync(_userId);

        availability.Should().Be(new AiAvailability(AiKeyState.NotConfigured, AiKeySource.None));
        availability.CanGenerate.Should().BeFalse();
        _openRouter.Verify(o => o.CheckKeyAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RejectedOwnKey_IsNotReplacedByTheApplicationKey()
    {
        SaveOwnKey(OwnKey);
        AnswerKeyCheck(key => new KeyCheckResult(key == OwnKey ? KeyCheckOutcome.Unauthorized : KeyCheckOutcome.Accepted));

        var availability = await Service(AppKey).GetAsync(_userId);

        availability.Should().Be(new AiAvailability(AiKeyState.Rejected, AiKeySource.User));
        _openRouter.Verify(o => o.CheckKeyAsync(AppKey, It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task OwnKeyWithoutCredits_IsNotReplacedByTheApplicationKey()
    {
        SaveOwnKey(OwnKey);
        AnswerKeyCheck(key => new KeyCheckResult(key == OwnKey ? KeyCheckOutcome.PaymentRequired : KeyCheckOutcome.Accepted));

        var availability = await Service(AppKey).GetAsync(_userId);

        availability.Should().Be(new AiAvailability(AiKeyState.NoCredits, AiKeySource.User));
    }

    [Fact]
    public async Task UnreadableOwnKey_CountsAsNone_AndIsFlagged()
    {
        SaveOwnKey(OwnKey, new UserSecretProtector(RandomNumberGenerator.GetBytes(32)));

        var withAppKey = await Service(AppKey).ResolveKeyAsync(_userId);
        var withoutAppKey = await Service().GetAsync(_userId);

        withAppKey.Should().Be(new ResolvedAiKey(AppKey, AiKeySource.Application, true));
        withoutAppKey.State.Should().Be(AiKeyState.NotConfigured);

        // Spec observability, "Account changes are logged", scenario "Saved key cannot be read".
        _logs.GetSnapshot().Should().Contain(r => r.Id.Name == "OwnKeyUnreadable" && r.Level == LogLevel.Warning
                                                  && r.GetStructuredStateValue("UserId") == _userId.ToString());
        _logs.GetSnapshot().Should().NotContain(r => r.Message.Contains(OwnKey));
    }

    [Theory]
    [InlineData(AiCallRefusal.Unauthorized, "Rejected")]
    [InlineData(AiCallRefusal.PaymentRequired, "NoCredits")]
    [InlineData(AiCallRefusal.Forbidden, null)]
    public void AReportedRefusal_IsLoggedWithTheNewState_NeverTheKey(AiCallRefusal refusal, string? newState)
    {
        // Spec observability, "Calls to OpenRouter are logged" (change add-application-logging, task 4.2).
        Service(AppKey).Report(OwnKey, refusal);

        var reported = _logs.GetSnapshot().Should().ContainSingle(r => r.Id.Name == "AiKeyStateReported").Subject;
        reported.Level.Should().Be(LogLevel.Information);
        reported.GetStructuredStateValue("Refusal").Should().Be(refusal.ToString());
        reported.GetStructuredStateValue("NewState").Should().Be(newState);
        _logs.GetSnapshot().Should().NotContain(r => r.Message.Contains(OwnKey));
    }

    [Fact]
    public async Task UnavailableProtection_TreatsEveryUserAsHavingNoOwnKey()
    {
        SaveOwnKey(OwnKey);
        var service = new AiGenerationAvailability(_db, UserSecretProtector.Unavailable, _openRouter.Object,
            new AiKeyStateCache(_time), _time, Options.Create(new OpenRouterOptions { ApiKey = AppKey }),
            new FakeLogger<AiGenerationAvailability>(_logs));

        var resolved = await service.ResolveKeyAsync(_userId);

        resolved.Source.Should().Be(AiKeySource.Application);
    }

    [Fact]
    public async Task WorkingKey_IsAvailable()
    {
        var availability = await Service(AppKey).GetAsync(_userId);

        availability.Should().Be(new AiAvailability(AiKeyState.Available, AiKeySource.Application));
        availability.CanGenerate.Should().BeTrue();
    }

    public static TheoryData<KeyCheckResult, AiKeyState> CheckResults => new()
    {
        { new KeyCheckResult(KeyCheckOutcome.Unauthorized), AiKeyState.Rejected },
        { new KeyCheckResult(KeyCheckOutcome.PaymentRequired), AiKeyState.NoCredits },
        { new KeyCheckResult(KeyCheckOutcome.Accepted, LimitRemaining: 0m), AiKeyState.NoCredits },
        { new KeyCheckResult(KeyCheckOutcome.Accepted, LimitRemaining: -0.5m), AiKeyState.NoCredits },
        { new KeyCheckResult(KeyCheckOutcome.Accepted, LimitRemaining: 0.01m), AiKeyState.Available },
        { new KeyCheckResult(KeyCheckOutcome.Accepted, ExpiresAt: new DateTimeOffset(2026, 12, 3, 9, 59, 0, TimeSpan.Zero)), AiKeyState.Rejected },
        { new KeyCheckResult(KeyCheckOutcome.Accepted, ExpiresAt: new DateTimeOffset(2026, 12, 3, 10, 1, 0, TimeSpan.Zero)), AiKeyState.Available },
        { new KeyCheckResult(KeyCheckOutcome.Accepted), AiKeyState.Available },
        { KeyCheckResult.Unknown, AiKeyState.Unknown },
    };

    [Theory]
    [MemberData(nameof(CheckResults))]
    public async Task KeyCheck_MapsToState(KeyCheckResult result, AiKeyState expected)
    {
        AnswerKeyCheck(_ => result);

        var availability = await Service(AppKey).GetAsync(_userId);

        availability.State.Should().Be(expected);
    }

    [Fact]
    public async Task UnknownState_StillAllowsGeneration()
    {
        AnswerKeyCheck(_ => KeyCheckResult.Unknown);

        var availability = await Service(AppKey).GetAsync(_userId);

        availability.CanGenerate.Should().BeTrue("spec: OpenRouter cannot be reached");
    }

    [Fact]
    public void ResolvedKey_DoesNotShowTheKey()
    {
        new ResolvedAiKey(OwnKey, AiKeySource.User, false).ToString().Should().NotContain(OwnKey);
    }
}
