using FluentAssertions;
using Fiszki.Tests.Integration.OAuth;
using Microsoft.Extensions.Logging;
using Xunit;
using Xunit.Abstractions;

namespace Fiszki.Tests.Integration.Observability;

/// <summary>
/// What the OAuth server library (OpenIddict) and ASP.NET Core write at Warning and above while OAuth requests fail,
/// as the exporter receives it: none of it may carry a code, a verifier, a token, a state or a code challenge
/// (spec observability, "No credentials or user content in logs"; change add-log-export, task 4.3 and design D4).
/// </summary>
public class LibraryLogPrivacyTests : IClassFixture<TestLoggingWebApplicationFactory>
{
    private const string Callback = "https://callback.example.net/oauth";

    private readonly TestLoggingWebApplicationFactory _factory;
    private readonly ITestOutputHelper _output;

    public LibraryLogPrivacyTests(TestLoggingWebApplicationFactory factory, ITestOutputHelper output)
    {
        _factory = factory;
        _output = output;
    }

    [Fact]
    public async Task FailingOAuthRequests_LeaveNoRequestValueInTheExportedLogs()
    {
        var unique = Guid.NewGuid().ToString("N")[..8];
        var state = $"state-lib-{unique}";
        var clientId = _factory.PublishClient(redirectUris: Callback);
        var pkce = new PkceRequest();
        using var flow = new OAuthFlow(_factory);

        // A client id that is neither pre-registered nor a metadata document address.
        await flow.Browser.GetAsync(pkce.AuthorizeUrl($"unknown-client-{unique}", Callback, state: state));
        // A redirect address the client did not register.
        await flow.Browser.GetAsync(pkce.AuthorizeUrl(clientId, $"https://elsewhere.example.net/{unique}", state: state));
        // A valid code, exchanged with a wrong verifier, then reused after a successful exchange.
        var code = await flow.GetCodeAsync(pkce.AuthorizeUrl(clientId, Callback, state: state));
        await flow.ExchangeCodeAsync(clientId, code, $"wrong-verifier-{unique}-0123456789012345678901234567890", Callback);
        var code2 = await flow.GetCodeAsync(pkce.AuthorizeUrl(clientId, Callback, state: state));
        var exchanged = await flow.ExchangeCodeAsync(clientId, code2, pkce.Verifier, Callback);
        var tokens = await exchanged.Content.ReadAsStringAsync();
        await flow.ExchangeCodeAsync(clientId, code2, pkce.Verifier, Callback);
        // A refresh token that does not exist.
        await flow.RefreshAsync(clientId, $"invalid-refresh-token-{unique}");

        var libraryLogs = _factory.Logs.Snapshot()
            .Where(l => !l.Category.StartsWith("Fiszki", StringComparison.Ordinal))
            .ToList();
        foreach (var log in libraryLogs)
        {
            _output.WriteLine($"{log.Level} {log.Category} [{log.EventName}]: {log.Message}");
        }

        // Start and stop of the host stay at Information on purpose (design D4).
        libraryLogs.Where(l => l.Category != "Microsoft.Hosting.Lifetime")
            .Should().OnlyContain(l => l.Level >= LogLevel.Warning, "library logs are sent from Warning up");
        var exported = _factory.Logs.Snapshot().Select(l => l.Describe()).ToList();
        foreach (var value in new[] { state, pkce.Challenge, pkce.Verifier, code, code2, $"wrong-verifier-{unique}", $"invalid-refresh-token-{unique}" })
        {
            exported.Should().NotContain(text => text.Contains(value, StringComparison.Ordinal), $"no log may contain '{value}'");
        }
        foreach (var token in TokenValues(tokens))
        {
            exported.Should().NotContain(text => text.Contains(token, StringComparison.Ordinal), "no log may contain an issued token");
        }
    }

    private static IEnumerable<string> TokenValues(string json)
    {
        using var document = System.Text.Json.JsonDocument.Parse(json);
        foreach (var name in new[] { "access_token", "refresh_token", "id_token" })
        {
            if (document.RootElement.TryGetProperty(name, out var value) && value.GetString() is { Length: > 0 } token)
            {
                yield return token;
            }
        }
    }
}
