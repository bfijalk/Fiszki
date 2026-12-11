using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace Fiszki.McpServer.Tests;

/// <summary>
/// A server with a missing or malformed issuer or resource address refuses to start, instead of starting and
/// then refusing every token (design D3, D10: the resource has no trailing slash, the issuer is written as the
/// tokens carry it).
/// </summary>
public class ConfigurationTests
{
    private sealed class ConfiguredFactory(string key, string value, string? environment = null) : McpServerFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseSetting(key, value);
            if (environment is not null)
            {
                builder.UseEnvironment(environment);
            }
        }
    }

    [Theory]
    [InlineData("OAuth:Issuer", "")]
    [InlineData("OAuth:Issuer", "fiszki.test")]
    [InlineData("OAuth:Issuer", "https://fiszki.test")]
    [InlineData("Mcp:ResourceUrl", "")]
    [InlineData("Mcp:ResourceUrl", "mcp.fiszki.test/mcp")]
    [InlineData("Mcp:ResourceUrl", "https://mcp.fiszki.test/mcp/")]
    [InlineData("Mcp:ResourceUrl", "https://mcp.fiszki.test/")]
    public void InvalidSetting_StopsTheServerAtStartup_NamingTheSetting(string key, string value)
    {
        using var factory = new ConfiguredFactory(key, value);

        var start = () => factory.CreateClient();

        start.Should().Throw<Exception>().Where(e => e.ToString().Contains(key));
    }

    [Theory]
    [InlineData("OAuth:Issuer", "http://fiszki.test/")]
    [InlineData("Mcp:ResourceUrl", "http://mcp.fiszki.test/mcp")]
    public void PlainHttp_OutsideDevelopmentAndTests_StopsTheServerAtStartup(string key, string value)
    {
        using var factory = new ConfiguredFactory(key, value, environment: "Production");

        var start = () => factory.CreateClient();

        start.Should().Throw<Exception>().Where(e => e.ToString().Contains(key) && e.ToString().Contains("HTTPS"));
    }
}
