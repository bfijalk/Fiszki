using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Fiszki.Tests.Integration;

/// <summary>
/// Hosts the whole web app in memory in test mode (in-memory database, seeded users, ephemeral OAuth keys,
/// settings from appsettings.Test.json).
/// </summary>
public class FiszkiWebApplicationFactory : WebApplicationFactory<Program>
{
    /// <summary>The MCP server address configured as the OAuth resource in appsettings.Test.json.</summary>
    public const string McpResource = "https://mcp.fiszki.test/mcp";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
    }
}
