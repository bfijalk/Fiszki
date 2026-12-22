using System.Diagnostics;
using FluentAssertions;
using Fiszki.Services.Commands;
using Fiszki.Services.Interfaces;
using Fiszki.Services.Models.Account;
using Fiszki.Tests.Integration.OAuth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Trace;
using Xunit;

namespace Fiszki.Tests.Integration.Observability;

/// <summary>
/// The website tracing as in <see cref="TracingWebApplicationFactory"/>, with the real OpenRouter client pointed at
/// an address nobody serves, so a key check makes a real outgoing HTTP call (and its client span) and then fails.
/// </summary>
public sealed class AccountTracingWebApplicationFactory : OAuthWebApplicationFactory
{
    public LockedCollection<Activity> Spans { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("OTEL_EXPORTER_OTLP_ENDPOINT", TracingWebApplicationFactory.UnusedOtlpEndpoint);
        builder.UseSetting("OpenRouter:UseFakeModel", "false");
        builder.UseSetting("OpenRouter:BaseUri", "http://127.0.0.1:1/api/v1/");
        builder.ConfigureTestServices(services =>
            services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddInMemoryExporter(Spans)));
    }
}

/// <summary>
/// Spec account-settings, "Passwords are not disclosed"; spec ai-generation-availability, "OpenRouter keys are not
/// disclosed" (task 9.5). On the website both actions run inside a Blazor event, whose spans carry no input values;
/// here they run through the same services in the traced host, so any span those services cause is checked.
/// </summary>
[Collection(TracingCollection.Name)]
public class AccountTracingTests : IClassFixture<AccountTracingWebApplicationFactory>
{
    private readonly AccountTracingWebApplicationFactory _factory;

    public AccountTracingTests(AccountTracingWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task SavingAKey_LeavesItInNoSpan()
    {
        const string key = "sk-or-v1-trace-key-4f1a9c7e2b";
        var (userId, _) = await OAuthPages.AddUserAsync(_factory.Services, "Secret123");

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var outcome = await scope.ServiceProvider.GetRequiredService<IUserOpenRouterKeyService>().SaveAsync(userId, key);
            outcome.Should().Be(SaveOwnKeyOutcome.SavedUnchecked, "OpenRouter cannot be reached at that address");
        }

        var call = await WaitForSpanAsync(s => s.Kind == ActivityKind.Client && Describe(s).Contains("127.0.0.1"));
        call.Should().NotBeNull("the key check is an outgoing HTTP call and is traced");
        _factory.Spans.Snapshot().Select(Describe).Should().NotContain(text => text.Contains(key));
    }

    [Fact]
    public async Task ChangingThePassword_LeavesNeitherPasswordInAnySpan()
    {
        const string current = "trace-current-7c2e91";
        const string next = "trace-new-3b8d45";
        var (userId, _) = await OAuthPages.AddUserAsync(_factory.Services, current);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IUserService>()
                .ChangePasswordAsync(new ChangePasswordCommand(userId, current, next, next));
        }

        var recorded = _factory.Spans.Snapshot().Select(Describe).ToList();
        recorded.Should().NotContain(text => text.Contains(current));
        recorded.Should().NotContain(text => text.Contains(next));
    }

    private async Task<Activity?> WaitForSpanAsync(Func<Activity, bool> match)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            var span = _factory.Spans.Snapshot().FirstOrDefault(match);
            if (span is not null)
            {
                return span;
            }
            await Task.Delay(50);
        }
        return null;
    }

    /// <summary>Everything a span carries as text: its name, tags, events and baggage.</summary>
    private static string Describe(Activity span) =>
        string.Join('\n', new[] { span.DisplayName, span.OperationName }
            .Concat(span.TagObjects.Select(t => $"{t.Key}={t.Value}"))
            .Concat(span.Events.SelectMany(e => e.Tags.Select(t => $"{e.Name}:{t.Key}={t.Value}")))
            .Concat(span.Baggage.Select(b => $"{b.Key}={b.Value}")));
}
