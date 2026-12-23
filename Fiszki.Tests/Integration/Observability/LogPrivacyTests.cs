using FluentAssertions;
using Fiszki.Services.Commands;
using Fiszki.Services.Interfaces;
using Fiszki.Services.Models.Generation;
using Fiszki.Tests.Integration.OAuth;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Fiszki.Tests.Integration.Observability;

/// <summary>
/// The flows that handle secrets and user content, each with distinctive values, and a search of everything the
/// log exporter received: message, attributes, exception and resource (spec observability, "No credentials or user
/// content in logs" and "How users are identified in logs"; change add-log-export, design D8).
/// </summary>
/// <remarks>
/// It checks what the exporter receives, not the code that writes the logs, so new events in any area are covered
/// as soon as these flows reach them.
/// </remarks>
public class LogPrivacyTests : IClassFixture<TestLoggingWebApplicationFactory>
{
    private const string Callback = "https://callback.example.net/oauth";

    private readonly TestLoggingWebApplicationFactory _factory;

    public LogPrivacyTests(TestLoggingWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task NoSecretValueUserContentOrFullAddress_ReachesTheExportedLogs()
    {
        var unique = Guid.NewGuid().ToString("N")[..8];
        var password = $"Pr1v4cy-Passw0rd-{unique}";
        var wrongPassword = $"Wr0ng-Passw0rd-{unique}";
        var passwordInEmailField = $"Typed1nto-Ema1l-{unique}";
        var registrationEmail = $"privacy-{unique}@example.com";
        var registrationPassword = $"Reg1ster-Passw0rd-{unique}";
        var state = $"state-privacy-{unique}";
        var ownKey = $"sk-or-v1-privacy-key-{unique}";
        var sourceText = $"privacy-source-{unique} " + new string('x', 80);

        // Sign-ins on the OAuth sign-in page: a correct one, a wrong password, and a password typed into the email field.
        var (_, signInEmail) = await OAuthPages.AddUserAsync(_factory.Services, password);
        var pkce = new PkceRequest();
        var authorizeUrl = pkce.AuthorizeUrl(_factory.PublishClient(redirectUris: Callback), Callback, state: state);
        using (var browser = _factory.CreateBrowser())
        {
            await browser.GetAsync(authorizeUrl);
            await OAuthPages.SignInAsync(browser, authorizeUrl, signInEmail, wrongPassword);
            await OAuthPages.SignInAsync(browser, authorizeUrl, passwordInEmailField, password);
            await OAuthPages.SignInAsync(browser, authorizeUrl, signInEmail, password);
            await browser.GetAsync(authorizeUrl);
        }

        Guid registeredId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<IUserService>();
            var registered = await users.RegisterAsync(new RegisterUserCommand(registrationEmail, registrationPassword));
            registeredId = registered.Id;
            var again = () => users.RegisterAsync(new RegisterUserCommand(registrationEmail, registrationPassword));
            await again.Should().ThrowAsync<Exception>("the address is taken");

            await scope.ServiceProvider.GetRequiredService<IUserOpenRouterKeyService>().SaveAsync(registered.Id, ownKey);

            var generation = scope.ServiceProvider.GetRequiredService<IGenerationService>();
            var job = await generation.StartAsync(new StartGenerationCommand
            {
                UserId = registered.Id,
                SourceText = sourceText,
                Language = "en",
                MaxCards = 3,
            });
            await WaitForJobAsync(generation, job.JobId);
        }

        var logs = _factory.Logs.Snapshot();
        // The flows reach the exporter, so the search below means something.
        logs.Should().Contain(l => l.EventName == "GenerationQueued" && l.Attribute("UserId") == registeredId.ToString());
        logs.Should().Contain(l => l.Category.EndsWith("UserOpenRouterKeyService", StringComparison.Ordinal));
        var exported = logs.Select(l => l.Describe()).ToList();
        var forbidden = new[]
        {
            password, wrongPassword, passwordInEmailField, registrationPassword, state, pkce.Challenge, pkce.Verifier,
            ownKey, $"privacy-source-{unique}", signInEmail, registrationEmail,
        };
        foreach (var value in forbidden)
        {
            exported.Should().NotContain(text => text.Contains(value, StringComparison.Ordinal),
                $"no log may contain the value '{value}'");
        }
    }

    private static async Task WaitForJobAsync(IGenerationService generation, Guid jobId)
    {
        for (var i = 0; i < 200; i++)
        {
            var status = await generation.GetStatusAsync(jobId);
            if (status.Status is GenerationStatusEnum.Completed or GenerationStatusEnum.Failed)
            {
                return;
            }
            await Task.Delay(25);
        }
        throw new TimeoutException("The generation job did not finish.");
    }
}
