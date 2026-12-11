using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Fiszki.Database;
using Fiszki.Database.Entities;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Fiszki.McpServer.Tests;

/// <summary>
/// Hosts the MCP server in memory (Test environment, in-memory database). Instead of discovering the Fiszki
/// web app, the server trusts one test signing key, and the tests issue their own access tokens with it.
/// </summary>
public class McpServerFactory : WebApplicationFactory<Program>
{
    public const string Issuer = "https://fiszki.test/";
    public const string Resource = "https://mcp.fiszki.test/mcp";
    public const string AllScopes = "leaderboard:read flashcards:read";

    public static readonly RsaSecurityKey SigningKey = new(RSA.Create(2048)) { KeyId = "test-signing-key" };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        builder.UseSetting("OAuth:Issuer", Issuer);
        builder.UseSetting("Mcp:ResourceUrl", Resource);
        builder.ConfigureTestServices(services =>
            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, jwt =>
            {
                var configuration = new OpenIdConnectConfiguration { Issuer = Issuer };
                configuration.SigningKeys.Add(SigningKey);
                jwt.Configuration = configuration;
                jwt.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
            }));
    }

    /// <summary>An access token as the Fiszki authorization server would issue it.</summary>
    public static string Token(
        Guid subject,
        string scope = AllScopes,
        string issuer = Issuer,
        string audience = Resource,
        DateTime? expires = null,
        SecurityKey? key = null)
    {
        var now = DateTime.UtcNow;
        var expiry = expires ?? now.AddMinutes(15);
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            IssuedAt = expiry.AddMinutes(-15),
            NotBefore = expiry.AddMinutes(-15),
            Expires = expiry,
            Subject = new ClaimsIdentity(new[] { new Claim("sub", subject.ToString()), new Claim("scope", scope) }),
            SigningCredentials = new SigningCredentials(key ?? SigningKey, SecurityAlgorithms.RsaSha256),
        });
    }

    /// <summary>Adds a user and returns its id and email.</summary>
    public async Task<(Guid Id, string Email)> AddUserAsync(UserRole role = UserRole.Basic, bool isActive = true, string? email = null)
    {
        var id = Guid.NewGuid();
        email ??= $"mcp-{id:N}@example.com";
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FiszkiDbContext>();
        db.Users.Add(new User { Id = id, Email = email, PasswordHash = "x", Role = role, IsActive = isActive, CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        return (id, email);
    }

    /// <summary>Runs an action on the database.</summary>
    public async Task WithDatabaseAsync(Func<FiszkiDbContext, Task> action)
    {
        await using var scope = Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<FiszkiDbContext>());
    }
}

/// <summary>Plain JSON-RPC calls to /mcp, as a host sends them over the Streamable HTTP transport.</summary>
public static class McpHttp
{
    public static async Task<HttpResponseMessage> PostAsync(HttpClient client, string? token, string method, object? @params = null, int id = 1)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent(
                JsonSerializer.Serialize(new { jsonrpc = "2.0", id, method, @params }),
                Encoding.UTF8,
                "application/json"),
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        request.Headers.Add("MCP-Protocol-Version", "2025-11-25");
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
        return await client.SendAsync(request);
    }

    public static Task<HttpResponseMessage> InitializeAsync(HttpClient client, string? token) =>
        PostAsync(client, token, "initialize", new
        {
            protocolVersion = "2025-11-25",
            capabilities = new { },
            clientInfo = new { name = "fiszki-tests", version = "1.0" },
        });

    /// <summary>The JSON-RPC message of a response, whether sent as plain JSON or as one server-sent event.</summary>
    public static async Task<JsonElement> MessageAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        var json = body.TrimStart().StartsWith('{')
            ? body
            : string.Join("\n", body.Split('\n').Where(l => l.StartsWith("data:", StringComparison.Ordinal)).Select(l => l["data:".Length..].Trim()));
        return JsonDocument.Parse(json).RootElement.Clone();
    }
}
