using System.Net;
using FluentAssertions;
using Fiszki.Services.Interfaces;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Fiszki.McpServer.Tests;

/// <summary>
/// Spec ai-generation-availability, "The website works without a key": the MCP server registers the same services
/// as the website, and neither a missing OpenRouter key nor a missing encryption key may stop it from starting.
/// </summary>
public class OpenRouterSettingsTests
{
    [Fact]
    public async Task InProduction_WithoutOpenRouterKeys_TheServerStartsAndAnswers()
    {
        await using var factory = new ProductionMcpServerFactory().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("OpenRouter:ApiKey", "");
            builder.UseSetting("OpenRouter:UserKeyEncryptionKey", "");
            builder.UseSetting("OpenRouter:UseFakeModel", "true");
        });
        using var client = factory.CreateClient();

        var response = await McpHttp.InitializeAsync(client, token: null);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "the server runs and still asks for a token");
        await using var scope = factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IUserSecretProtector>().IsAvailable.Should().BeFalse();
        var resolve = () => scope.ServiceProvider.GetRequiredService<IAiGenerationAvailability>();
        resolve.Should().NotThrow();
    }
}
