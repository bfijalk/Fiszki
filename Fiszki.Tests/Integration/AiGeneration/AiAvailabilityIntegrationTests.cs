using System.Collections.Concurrent;
using System.Net;
using System.Text;
using FluentAssertions;
using Fiszki.Services.Interfaces;
using Fiszki.Services.Interfaces.OpenRouter;
using Fiszki.Services.Models.AiGeneration;
using Fiszki.Services.Models.OpenRouter;
using Fiszki.Services.Services.OpenRouter;
using Fiszki.Tests.Integration.OAuth;
using Fiszki.Tests.OAuth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Fiszki.Tests.Integration.AiGeneration;

/// <summary>Collects every log entry of the application under test.</summary>
public sealed class CollectingLoggerProvider : ILoggerProvider
{
    public ConcurrentQueue<(LogLevel Level, string Message)> Entries { get; } = new();

    public ILogger CreateLogger(string categoryName) => new Logger(Entries);

    public void Dispose() { }

    private sealed class Logger(ConcurrentQueue<(LogLevel, string)> entries) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => entries.Enqueue((logLevel, formatter(state, exception)));
    }
}

/// <summary>
/// Spec ai-generation-availability, "The website works without a key" and "States of a key"; spec account-settings,
/// "Saving a key needs the encryption key". The regression: the website must start and create its generation
/// services without any OpenRouter key.
/// </summary>
public class AiAvailabilityIntegrationTests
{
    private static void WithoutAnyKey(IWebHostBuilder builder, CollectingLoggerProvider logs)
    {
        builder.UseSetting("OpenRouter:ApiKey", "");
        builder.UseSetting("OpenRouter:UserKeyEncryptionKey", "");
        builder.UseSetting("OpenRouter:UseFakeModel", "false");
        builder.ConfigureLogging(logging => logging.AddProvider(logs));
    }

    [Fact]
    public async Task TestMode_WithoutAnyKey_StartsAndCreatesTheGenerationServices()
    {
        var logs = new CollectingLoggerProvider();
        await using var factory = new FiszkiWebApplicationFactory().WithWebHostBuilder(b => WithoutAnyKey(b, logs));
        using var client = factory.CreateClient();

        (await client.GetAsync("/")).StatusCode.Should().Be(HttpStatusCode.OK);

        await using var scope = factory.Services.CreateAsyncScope();
        var resolve = () => scope.ServiceProvider.GetRequiredService<IGenerationService>();
        resolve.Should().NotThrow("the Generate page injects it, and a failure here ends the user's connection");
        var availability = await scope.ServiceProvider.GetRequiredService<IAiGenerationAvailability>().GetAsync(Guid.NewGuid());
        availability.Should().Be(new AiAvailability(AiKeyState.NotConfigured, AiKeySource.None));
        scope.ServiceProvider.GetRequiredService<IUserSecretProtector>().IsAvailable
            .Should().BeTrue("test mode uses a temporary encryption key");
        logs.Entries.Should().Contain(e => e.Level == LogLevel.Warning && e.Message.Contains("AI generation needs an OpenRouter key"));
    }

    [Fact]
    public async Task Production_WithoutAnyKey_StartsWithoutPersonalKeys()
    {
        var logs = new CollectingLoggerProvider();
        await using var factory = new ProductionLikeWebApplicationFactory().WithWebHostBuilder(b => WithoutAnyKey(b, logs));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });

        (await client.GetAsync("/")).StatusCode.Should().Be(HttpStatusCode.OK);

        await using var scope = factory.Services.CreateAsyncScope();
        var resolve = () => scope.ServiceProvider.GetRequiredService<IGenerationService>();
        resolve.Should().NotThrow();
        (await scope.ServiceProvider.GetRequiredService<IAiGenerationAvailability>().GetAsync(Guid.NewGuid()))
            .State.Should().Be(AiKeyState.NotConfigured);
        scope.ServiceProvider.GetRequiredService<IUserSecretProtector>().IsAvailable.Should().BeFalse();
        logs.Entries.Should().Contain(e => e.Level == LogLevel.Critical && e.Message.Contains("OpenRouter:UserKeyEncryptionKey is not set."));
        logs.Entries.Should().Contain(e => e.Level == LogLevel.Warning && e.Message.Contains("AI generation needs an OpenRouter key"));
    }

    [Fact]
    public async Task FakeModelSetting_OutsideTestMode_IsIgnoredWithAWarning()
    {
        var logs = new CollectingLoggerProvider();
        await using var factory = new ProductionLikeWebApplicationFactory().WithWebHostBuilder(b =>
        {
            WithoutAnyKey(b, logs);
            b.UseSetting("OpenRouter:UseFakeModel", "true");
        });

        await using var scope = factory.Services.CreateAsyncScope();

        (await scope.ServiceProvider.GetRequiredService<IAiGenerationAvailability>().GetAsync(Guid.NewGuid()))
            .State.Should().Be(AiKeyState.NotConfigured, "the real key resolution is used");
        logs.Entries.Should().Contain(e => e.Level == LogLevel.Warning && e.Message.Contains("OpenRouter:UseFakeModel is ignored"));
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    /// <summary>OpenRouter's key endpoint, answering by the key it is asked about.</summary>
    private static readonly StubHttpMessageHandler OpenRouterStub = new(async (request, cancellationToken) =>
    {
        request.RequestUri!.AbsolutePath.Should().Be("/api/v1/key");
        switch (request.Headers.Authorization?.Parameter)
        {
            case "key-working":
                return Json(HttpStatusCode.OK, """{"data":{"limit_remaining":null,"expires_at":null}}""");
            case "key-limit-used-up":
                return Json(HttpStatusCode.OK, """{"data":{"limit":5,"limit_remaining":0,"expires_at":null}}""");
            case "key-no-credits":
                return Json(HttpStatusCode.PaymentRequired, """{"error":{"code":402,"message":"Insufficient credits"}}""");
            case "key-slow":
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return Json(HttpStatusCode.OK, "{}");
            default:
                return Json(HttpStatusCode.Unauthorized, """{"error":{"code":401,"message":"No auth credentials found"}}""");
        }
    });

    [Fact]
    public async Task KeyStates_FromStubbedOpenRouterAnswers()
    {
        await using var factory = new FiszkiWebApplicationFactory().WithWebHostBuilder(b =>
        {
            b.UseSetting("OpenRouter:ApiKey", "key-working");
            b.UseSetting("OpenRouter:UseFakeModel", "false");
            b.ConfigureTestServices(services => services.AddScoped<IOpenRouterChatService>(sp => new OpenRouterChatService(
                new HttpClient(OpenRouterStub, disposeHandler: false) { BaseAddress = new Uri("https://openrouter.test/api/v1/") },
                sp.GetRequiredService<IOptions<OpenRouterOptions>>(),
                NullLogger<OpenRouterChatService>.Instance)));
        });
        await using var scope = factory.Services.CreateAsyncScope();
        var availability = scope.ServiceProvider.GetRequiredService<IAiGenerationAvailability>();

        (await availability.GetAsync(Guid.NewGuid())).Should().Be(new AiAvailability(AiKeyState.Available, AiKeySource.Application));
        (await availability.GetKeyStateAsync("key-limit-used-up")).Should().Be(AiKeyState.NoCredits);
        (await availability.GetKeyStateAsync("key-no-credits")).Should().Be(AiKeyState.NoCredits);
        (await availability.GetKeyStateAsync("key-revoked")).Should().Be(AiKeyState.Rejected);
        var slow = await availability.GetKeyStateAsync("key-slow");
        slow.Should().Be(AiKeyState.Unknown);
        new AiAvailability(slow, AiKeySource.User).CanGenerate.Should().BeTrue("spec: OpenRouter cannot be reached");
    }
}
