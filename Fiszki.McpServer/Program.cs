using Fiszki.Database;
using Fiszki.McpServer.Authentication;
using Fiszki.McpServer.Observability;
using Fiszki.McpServer.Tools;
using Fiszki.Services;
using Fiszki.Services.Hosting;
using ModelContextProtocol.Extensions.Apps;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// The same database and domain services as the web app (change add-mcp-server, design D2): the tools use
// the same rules, so the ranking and the access to flashcards cannot drift apart. The MCP server only reads.
var isTestEnvironment = builder.Environment.IsEnvironment("Test");
if (isTestEnvironment)
{
    builder.Services.AddDbContext<FiszkiDbContext>(options => options.UseInMemoryDatabase("FiszkiMcpTestDb"));
}
else
{
    builder.Services.AddDbContext<FiszkiDbContext>(options =>
        options.UseNpgsql(builder.Configuration.GetConnectionString("FiszkiDatabase")));
}
// The MCP server never generates flashcards or stores OpenRouter keys, so it passes the default host options.
builder.Services.AddFiszkiServices(builder.Configuration, new FiszkiServicesHostOptions());

// OAuth protected resource: access tokens from the Fiszki web app (design D3). Plain-HTTP metadata only
// for local development and tests.
builder.AddFiszkiMcpAuthentication(allowHttpMetadata: builder.Environment.IsDevelopment() || isTestEnvironment);

// MCP server over the Streamable HTTP transport. Stateless: the tools make no requests back to the
// client (sampling, elicitation), so no session state is kept and the server can restart freely
// (design D1).
builder.Services.AddHttpContextAccessor();
builder.Services
    .AddMcpServer(options => options.ServerInfo = new() { Name = "Fiszki", Version = "1.0.0" })
    .WithHttpTransport(options => options.Stateless = true)
    .WithTools<FiszkiTools>()
    .WithResources<FiszkiResources>()
    // Writes _meta.ui.resourceUri on tools marked [McpAppUi] (MCP Apps, design D8); after WithTools.
    .WithMcpApps();

// Metrics and traces for the local monitoring stack, in the Development and Test environments only
builder.AddFiszkiTelemetry();

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<ScopeCheckMiddleware>();

// The endpoint lives at /mcp and needs a valid access token; the protected resource metadata is served by
// the MCP authentication handler at /.well-known/oauth-protected-resource/mcp.
app.MapMcp("/mcp").RequireAuthorization();
app.MapFiszkiMetrics();

if (!isTestEnvironment)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<FiszkiDbContext>();
    // The same startup events as the website's (change add-application-logging, design D7).
    if (await db.Database.CanConnectAsync())
    {
        StartupLog.DatabaseReachable(app.Logger);
    }
    else
    {
        StartupLog.DatabaseUnreachable(app.Logger);
    }
}

app.Run();

/// <summary>Visible to integration tests (WebApplicationFactory).</summary>
public partial class Program;
