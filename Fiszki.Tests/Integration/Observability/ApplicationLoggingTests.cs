using FluentAssertions;
using Fiszki.Observability;
using Fiszki.Tests.Integration.OAuth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Fiszki.Tests.Integration.Observability;

/// <summary>Production with OAuth keys that cannot be used, and a logs endpoint.</summary>
public sealed class BrokenKeysLoggingWebApplicationFactory : ProductionLikeWebApplicationFactory
{
    public LockedCollection<CapturedLog> Logs { get; } = new();

    protected override void ConfigureKeys(IWebHostBuilder builder)
    {
        builder.UseSetting("OAuth:SigningKey", "-----BEGIN PRIVATE KEY-----\nnot a key\n-----END PRIVATE KEY-----");
        builder.UseSetting("OAuth:EncryptionKey", "too-short");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting(TelemetrySetup.OtlpLogsEndpointSetting, LoggingWebApplicationFactory.UnusedOtlpLogsEndpoint);
        LogCaptureSetup.CaptureInto(builder, Logs);
    }
}

/// <summary>Spec observability, "Startup is logged" (change add-application-logging, task 1.1).</summary>
public class StartupLoggingTests : IClassFixture<BrokenKeysLoggingWebApplicationFactory>
{
    private readonly BrokenKeysLoggingWebApplicationFactory _factory;

    public StartupLoggingTests(BrokenKeysLoggingWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task UnusableOAuthKeys_AreLoggedAsCriticalWithTheProblem_WithoutKeyMaterial()
    {
        using var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
        });
        await client.GetAsync("/");

        var log = await LogCaptureSetup.WaitForAsync(_factory.Logs, l => l.EventName == "OAuthSwitchedOff");
        log.Should().NotBeNull("the website says at startup that OAuth is off");
        log!.Level.Should().Be(LogLevel.Critical);
        log.EventId.Should().Be(1011);
        log.Attribute("Problem").Should().NotBeNullOrEmpty("the reason is logged");
        _factory.Logs.Snapshot().Select(l => l.Describe()).Should()
            .NotContain(text => text.Contains("not a key") || text.Contains("too-short"), "no key material is logged");
        // The check runs in the background once the website listens (spec observability, "Start does not wait for
        // the database"), so its event comes after the start.
        var reachable = await LogCaptureSetup.WaitForAsync(_factory.Logs, l => l.EventName == "DatabaseReachable");
        reachable.Should().NotBeNull("the database check at startup is logged (the factory's in-memory database can be reached)");
        reachable!.Level.Should().Be(LogLevel.Information);
        _factory.Logs.Snapshot().Should().NotContain(l => l.EventName == "DatabaseUnreachable");
    }
}

/// <summary>Spec observability, "OAuth decisions are logged" (change add-application-logging, tasks 5.1 to 5.3).</summary>
public class OAuthLoggingTests : IClassFixture<TestLoggingWebApplicationFactory>
{
    private const string Callback = "https://callback.example.net/oauth";

    private readonly TestLoggingWebApplicationFactory _factory;

    public OAuthLoggingTests(TestLoggingWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task AnInvalidCodeAtTheTokenEndpoint_IsAWarningWithTheErrorCode_WithoutTheCodeOrVerifier()
    {
        var clientId = _factory.PublishClient(redirectUris: Callback);
        var pkce = new PkceRequest();
        using var flow = new OAuthFlow(_factory);
        var code = await flow.GetCodeAsync(pkce.AuthorizeUrl(clientId, Callback));
        var verifier = "wrong-verifier-" + Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");

        var response = await flow.ExchangeCodeAsync(clientId, code, verifier, Callback);
        (await OAuthFlow.JsonAsync(response)).GetProperty("error").GetString().Should().Be("invalid_grant");

        var log = await LogCaptureSetup.WaitForAsync(_factory.Logs, l =>
            l.EventName == "OAuthErrorReturned" && l.Attribute("ClientId") == clientId);
        log.Should().NotBeNull("OpenIddict's own refusal is logged");
        log!.Level.Should().Be(LogLevel.Warning);
        log.Attribute("Endpoint").Should().Be("token");
        log.Attribute("Error").Should().Be("invalid_grant");
        _factory.Logs.Snapshot().Select(l => l.Describe()).Should()
            .NotContain(text => text.Contains(code) || text.Contains(verifier));
    }

    [Fact]
    public async Task ASilentRequestWithoutASession_IsLoggedAtInformation()
    {
        var clientId = _factory.PublishClient(redirectUris: Callback);
        using var flow = new OAuthFlow(_factory);

        await flow.Browser.GetAsync(new PkceRequest().AuthorizeUrl(clientId, Callback) + "&prompt=none");

        var log = await LogCaptureSetup.WaitForAsync(_factory.Logs, l =>
            l.EventName == "OAuthErrorReturned" && l.Attribute("ClientId") == clientId);
        log.Should().NotBeNull();
        log!.Attribute("Error").Should().Be("login_required");
        log.Attribute("Endpoint").Should().Be("authorization");
        log.Level.Should().Be(LogLevel.Information, "an unanswerable silent request is not a problem");
    }

    [Fact]
    public async Task AGrantedConsent_ThenTheCodeAndTokens_AreLoggedWithAccountClientScopesAndGrant()
    {
        var (userId, email) = await OAuthPages.AddUserAsync(_factory.Services, "Consent-Passw0rd");
        var clientId = _factory.PublishClient(redirectUris: Callback);
        var pkce = new PkceRequest();
        using var flow = new OAuthFlow(_factory);

        var code = await flow.GetCodeAsync(pkce.AuthorizeUrl(clientId, Callback), email, "Consent-Passw0rd");
        var tokens = await flow.ExchangeCodeAsync(clientId, code, pkce.Verifier, Callback);
        tokens.IsSuccessStatusCode.Should().BeTrue();

        var mine = _factory.Logs.Snapshot().Where(l => l.Attribute("ClientId") == clientId).ToList();
        mine.Should().Contain(l => l.EventName == "ClientMetadataDocumentResolved", "the client came from a metadata document");
        var granted = mine.Single(l => l.EventName == "ConsentGranted");
        granted.Attribute("UserId").Should().Be(userId.ToString());
        granted.Attribute("Scopes").Should().Contain("leaderboard:read").And.Contain("flashcards:read");
        mine.Single(l => l.EventName == "AuthorizationCodeIssued").Attribute("ConsentRemembered").Should().Be("False");
        var issued = mine.Single(l => l.EventName == "TokensIssued");
        issued.Level.Should().Be(LogLevel.Information);
        issued.Attribute("UserId").Should().Be(userId.ToString());
        issued.Attribute("GrantType").Should().Be("authorization_code");
        _factory.Logs.Snapshot().Select(l => l.Describe()).Should()
            .NotContain(text => text.Contains(code) || text.Contains(pkce.Verifier) || text.Contains(email));
    }

    [Fact]
    public async Task ADeniedConsent_IsLoggedAsTheUsersDecision()
    {
        var (userId, email) = await OAuthPages.AddUserAsync(_factory.Services, "Consent-Passw0rd");
        var clientId = _factory.PublishClient(redirectUris: Callback);
        using var flow = new OAuthFlow(_factory);

        var toConsent = await flow.AuthorizeAsync(new PkceRequest().AuthorizeUrl(clientId, Callback), email, "Consent-Passw0rd");
        await flow.DecideAsync(toConsent, "deny");

        var mine = _factory.Logs.Snapshot().Where(l => l.Attribute("ClientId") == clientId).ToList();
        mine.Single(l => l.EventName == "ConsentDenied").Attribute("UserId").Should().Be(userId.ToString());
        mine.Single(l => l.EventName == "OAuthErrorReturned").Should()
            .Match<CapturedLog>(l => l.Attribute("Error") == "access_denied" && l.Level == LogLevel.Information);
    }

    [Fact]
    public async Task DisconnectingAnApp_IsLoggedWithTheClientAndRevokedTokenCount()
    {
        // Spec observability, "Connected app changes are logged" (task 5.3).
        var (userId, email) = await OAuthPages.AddUserAsync(_factory.Services, "Consent-Passw0rd");
        var clientId = _factory.PublishClient(redirectUris: Callback);
        var pkce = new PkceRequest();
        using var flow = new OAuthFlow(_factory);
        var code = await flow.GetCodeAsync(pkce.AuthorizeUrl(clientId, Callback), email, "Consent-Passw0rd");
        (await flow.ExchangeCodeAsync(clientId, code, pkce.Verifier, Callback)).IsSuccessStatusCode.Should().BeTrue();

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var apps = scope.ServiceProvider.GetRequiredService<Fiszki.OAuth.ConnectedApps.IConnectedAppsService>();
            var app = (await apps.ListAsync(userId)).Single();
            await apps.DisconnectAsync(userId, app.ApplicationId);
        }

        var disconnected = _factory.Logs.Snapshot().Single(l => l.EventName == "AppDisconnected" && l.Attribute("UserId") == userId.ToString());
        disconnected.Level.Should().Be(LogLevel.Information);
        disconnected.Attribute("ClientId").Should().Be(clientId);
        int.Parse(disconnected.Attribute("RevokedTokenCount")!).Should().BeGreaterThan(0, "the code and the issued tokens are revoked");
    }

    [Fact]
    public async Task AccessTokens_CarryTheClientId_SoTheMcpServerCanLogIt()
    {
        // Change add-application-logging, task 6.1 and design D4.
        var (_, email) = await OAuthPages.AddUserAsync(_factory.Services, "Consent-Passw0rd");
        var clientId = _factory.PublishClient(redirectUris: Callback);
        var pkce = new PkceRequest();
        using var flow = new OAuthFlow(_factory);
        var code = await flow.GetCodeAsync(pkce.AuthorizeUrl(clientId, Callback), email, "Consent-Passw0rd");

        var tokens = await OAuthFlow.JsonAsync(await flow.ExchangeCodeAsync(clientId, code, pkce.Verifier, Callback));

        var payload = OAuthFlow.JwtPayload(tokens.GetProperty("access_token").GetString()!);
        payload.TryGetProperty("client_id", out var claim).Should().BeTrue("the MCP server reads the client id from the token");
        claim.GetString().Should().Be(clientId);
    }

    [Fact]
    public async Task ARequestOverTheRateLimit_IsLoggedWithThePath_WithoutTheAddress()
    {
        const string address = "203.0.113.77";
        using var browser = _factory.CreateBrowser();
        browser.DefaultRequestHeaders.Add(TestRemoteAddressFilter.Header, address);

        for (var i = 0; i < 31; i++)
        {
            await browser.GetAsync(new PkceRequest().AuthorizeUrl(LoggingWebApplicationFactory.MissingClientId(), Callback));
        }

        var log = await LogCaptureSetup.WaitForAsync(_factory.Logs, l => l.EventName == "OAuthRateLimited");
        log.Should().NotBeNull("the refused request is logged");
        log!.Level.Should().Be(LogLevel.Warning);
        log.Attribute("Path").Should().Be("/connect/authorize");
        _factory.Logs.Snapshot().Select(l => l.Describe()).Should().NotContain(text => text.Contains(address));
    }
}

/// <summary>Spec observability, "Routine reads are not logged above Debug" (change add-application-logging, task 7.2).</summary>
public class ReadLoggingTests : IClassFixture<TestLoggingWebApplicationFactory>
{
    private readonly TestLoggingWebApplicationFactory _factory;

    public ReadLoggingTests(TestLoggingWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task ListingFlashcards_ReadingTheLeaderboard_AndPollingAGeneration_WriteNothingAboveDebug()
    {
        // The seeded test user (TestDataSeeder) has flashcards and a place on the leaderboard.
        var userId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        await using var scope = _factory.Services.CreateAsyncScope();
        var flashcards = scope.ServiceProvider.GetRequiredService<Fiszki.Services.Interfaces.IFlashcardService>();
        var leaderboard = scope.ServiceProvider.GetRequiredService<Fiszki.Services.Interfaces.ILeaderboardService>();
        var generation = scope.ServiceProvider.GetRequiredService<Fiszki.Services.Interfaces.IGenerationService>();
        var job = await generation.StartAsync(new Fiszki.Services.Commands.StartGenerationCommand
        {
            UserId = userId,
            SourceText = "a source text long enough for the validator to accept it as input",
            Language = "en",
            MaxCards = 2,
        });
        for (var i = 0; i < 200 && (await generation.GetStatusAsync(job.JobId)).Status is not
                 (Fiszki.Services.Models.Generation.GenerationStatusEnum.Completed or Fiszki.Services.Models.Generation.GenerationStatusEnum.Failed); i++)
        {
            await Task.Delay(20);
        }
        var before = _factory.Logs.Snapshot().Count;

        await flashcards.ListAsync(userId);
        await flashcards.GetSummaryAsync(userId);
        await leaderboard.GetAsync(userId, 1);
        for (var i = 0; i < 5; i++)
        {
            await generation.GetStatusAsync(job.JobId);
        }

        _factory.Logs.Snapshot().Skip(before)
            .Where(l => l.Category.StartsWith("Fiszki", StringComparison.Ordinal) && l.Level >= LogLevel.Information)
            .Should().BeEmpty("reads and status checks are not logged above Debug");
    }
}
