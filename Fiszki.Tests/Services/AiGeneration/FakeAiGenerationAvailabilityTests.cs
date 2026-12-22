using FluentAssertions;
using Fiszki.Database;
using Fiszki.Database.Entities;
using Fiszki.Services;
using Fiszki.Services.Hosting;
using Fiszki.Services.Interfaces;
using Fiszki.Services.Models.AiGeneration;
using Fiszki.Services.Models.OpenRouter;
using Fiszki.Services.Services;
using Fiszki.Services.Services.AiGeneration;
using Fiszki.Tests.Helpers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Fiszki.Tests.Services.AiGeneration;

/// <summary>Spec ai-generation-availability, "Fake AI model in test mode"; design D6, D11.</summary>
public class FakeAiGenerationAvailabilityTests : IDisposable
{
    private readonly FiszkiDbContext _db = TestDbContextFactory.CreateInMemoryContext();
    private readonly UserSecretProtector _protector = new(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
    private readonly Guid _userId = Guid.NewGuid();

    public FakeAiGenerationAvailabilityTests()
    {
        _db.Users.Add(new User { Id = _userId, Email = "user@example.com", PasswordHash = "x" });
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    private FakeAiGenerationAvailability Fake(string appKey = "") =>
        new(_db, _protector, Options.Create(new OpenRouterOptions { ApiKey = appKey }));

    private void SaveOwnKey(string key)
    {
        _db.Users.Single(u => u.Id == _userId).OpenRouterKeyEncrypted = _protector.Protect(_userId, key);
        _db.SaveChanges();
    }

    [Fact]
    public async Task NoKeyAtAll_IsAvailable()
    {
        (await Fake().GetAsync(_userId)).Should().Be(new AiAvailability(AiKeyState.Available, AiKeySource.None));
    }

    [Fact]
    public async Task OwnKeyContainingRejected_IsRejected_AndNotReplacedByTheApplicationKey()
    {
        SaveOwnKey("sk-or-v1-rejected-seeded");

        (await Fake("app-key").GetAsync(_userId)).Should().Be(new AiAvailability(AiKeyState.Rejected, AiKeySource.User));
    }

    [Fact]
    public async Task AnyOtherOwnKey_IsAvailable()
    {
        SaveOwnKey("sk-or-v1-working-test");

        (await Fake("app-key").GetAsync(_userId)).Should().Be(new AiAvailability(AiKeyState.Available, AiKeySource.User));
    }

    [Theory]
    [InlineData("sk-or-v1-rejected-by-test", AiKeyState.Rejected)]
    [InlineData("sk-or-v1-REJECTED", AiKeyState.Rejected)]
    [InlineData("sk-or-v1-anything-else", AiKeyState.Available)]
    public async Task KeyChecks_FollowTheRule(string key, AiKeyState expected)
    {
        (await Fake().CheckKeyNowAsync(key)).Should().Be(expected);
        (await Fake().GetKeyStateAsync(key)).Should().Be(expected);
    }

    [Fact]
    public async Task Report_ChangesNothing()
    {
        var fake = Fake("app-key");

        fake.Report("app-key", AiCallRefusal.Unauthorized);

        (await fake.GetAsync(_userId)).State.Should().Be(AiKeyState.Available);
    }

    private static (IAiGenerationAvailability Availability, AiGenerationSetupStatus Setup) Registered(
        FiszkiServicesHostOptions host, params (string Key, string Value)[] settings)
    {
        var services = new ServiceCollection();
        services.AddSingleton(TestDbContextFactory.CreateInMemoryContext());
        services.AddFiszkiServices(
            new ConfigurationBuilder().AddInMemoryCollection(settings.Select(s => new KeyValuePair<string, string?>(s.Key, s.Value))).Build(),
            host);
        var provider = services.BuildServiceProvider();
        var scope = provider.CreateScope();
        return (scope.ServiceProvider.GetRequiredService<IAiGenerationAvailability>(),
            provider.GetRequiredService<AiGenerationSetupStatus>());
    }

    [Fact]
    public void FakeSetting_InTestMode_RegistersTheFake()
    {
        var (availability, setup) = Registered(new FiszkiServicesHostOptions(IsTestMode: true), ("OpenRouter:UseFakeModel", "true"));

        availability.Should().BeOfType<FakeAiGenerationAvailability>();
        setup.Should().Be(new AiGenerationSetupStatus(true, true, false));
    }

    [Fact]
    public void FakeSetting_OutsideTestMode_IsIgnored()
    {
        var (availability, setup) = Registered(new FiszkiServicesHostOptions(IsDevelopment: true),
            ("OpenRouter:UseFakeModel", "true"), ("OpenRouter:ApiKey", "app-key"));

        availability.Should().BeOfType<AiGenerationAvailability>();
        setup.Should().Be(new AiGenerationSetupStatus(true, false, true));
    }

    [Fact]
    public void WithoutFakeSetting_TheRealServiceIsUsed_EvenInTestMode()
    {
        var (availability, setup) = Registered(new FiszkiServicesHostOptions(IsTestMode: true));

        availability.Should().BeOfType<AiGenerationAvailability>();
        setup.Should().Be(new AiGenerationSetupStatus(false, false, false));
    }
}
