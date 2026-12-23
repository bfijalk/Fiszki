using System.Security.Claims;
using Fiszki.Services.Interfaces;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using ModelContextProtocol.AspNetCore.Authentication;
using ModelContextProtocol.Authentication;

namespace Fiszki.McpServer.Authentication;

/// <summary>Settings that tie the MCP server to the Fiszki authorization server.</summary>
public sealed class McpServerOptions
{
    /// <summary>The Fiszki web app's issuer, e.g. https://fiszki.azurewebsites.net/ (section OAuth).</summary>
    public string Issuer { get; set; } = string.Empty;

    /// <summary>This server's MCP address, exactly as users enter it, e.g. https://fiszki-mcp.azurewebsites.net/mcp.</summary>
    public string ResourceUrl { get; set; } = string.Empty;
}

/// <summary>The scopes of the Fiszki authorization server that the tools need.</summary>
public static class McpScopes
{
    public const string LeaderboardRead = "leaderboard:read";
    public const string FlashcardsRead = "flashcards:read";
}

/// <summary>
/// The MCP server as an OAuth protected resource (spec mcp-server; design D3 of change add-mcp-server):
/// JWT access tokens from Fiszki are validated against its published keys, and a request without a valid
/// token gets 401 with the address of the protected resource metadata.
/// </summary>
public static partial class McpAuthenticationSetup
{
    public static WebApplicationBuilder AddFiszkiMcpAuthentication(this WebApplicationBuilder builder, bool allowHttpMetadata)
    {
        var options = new McpServerOptions
        {
            Issuer = builder.Configuration["OAuth:Issuer"] ?? string.Empty,
            ResourceUrl = builder.Configuration["Mcp:ResourceUrl"] ?? string.Empty,
        };
        Validate(options, requireHttps: !allowHttpMetadata);
        builder.Services.AddSingleton(options);

        builder.Services
            .AddAuthentication(authentication =>
            {
                authentication.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                authentication.DefaultChallengeScheme = McpAuthenticationDefaults.AuthenticationScheme;
            })
            .AddJwtBearer(jwt =>
            {
                // Discovery and signing keys come from the Fiszki web app.
                jwt.Authority = options.Issuer;
                jwt.RequireHttpsMetadata = !allowHttpMetadata;
                // Keep "sub" and "scope" as they are in the token.
                jwt.MapInboundClaims = false;
                jwt.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = options.Issuer,
                    ValidateAudience = true,
                    ValidAudience = options.ResourceUrl,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = "sub",
                };
                // The token's subject must be an active Fiszki user, checked on every request (design D4), so a
                // deactivated account loses access at once even while its token is still valid.
                jwt.Events = new JwtBearerEvents
                {
                    OnTokenValidated = RequireActiveUserAsync,
                    // Only the exception's type: IdentityModel keeps personal data out of its messages, and the
                    // type says enough (change add-application-logging, design D4).
                    OnAuthenticationFailed = context =>
                    {
                        Log.McpTokenRejected(LoggerOf(context.HttpContext), context.Exception.GetType().Name);
                        return Task.CompletedTask;
                    },
                    // No token at all is the first step of discovery, not a problem.
                    OnChallenge = context =>
                    {
                        if (context.AuthenticateFailure is null)
                        {
                            Log.McpTokenMissing(LoggerOf(context.HttpContext));
                        }
                        return Task.CompletedTask;
                    },
                };
            })
            .AddMcp(mcp =>
            {
                // Served at /.well-known/oauth-protected-resource/mcp (RFC 9728), and named in the
                // WWW-Authenticate header of every 401. The resource is configured, never taken from the request.
                mcp.ResourceMetadata = new ProtectedResourceMetadata
                {
                    Resource = options.ResourceUrl,
                    AuthorizationServers = { options.Issuer },
                    ScopesSupported = { McpScopes.LeaderboardRead, McpScopes.FlashcardsRead },
                    ResourceName = "Fiszki",
                };
            });

        builder.Services.AddAuthorization();
        return builder;
    }

    /// <summary>
    /// Stops the server at startup when the issuer or the resource address is missing or malformed. Either mistake
    /// would otherwise let the server start and then refuse every token, because both are compared exactly with
    /// the tokens' iss and aud (design D10).
    /// </summary>
    private static void Validate(McpServerOptions options, bool requireHttps)
    {
        var issuer = AbsoluteUrl("OAuth:Issuer", options.Issuer, requireHttps);
        if (issuer.AbsoluteUri != options.Issuer)
        {
            throw new InvalidOperationException(
                $"OAuth:Issuer must be written as \"{issuer.AbsoluteUri}\", the form the tokens' iss carries, not \"{options.Issuer}\".");
        }

        var resource = AbsoluteUrl("Mcp:ResourceUrl", options.ResourceUrl, requireHttps);
        if (resource.AbsolutePath != "/mcp" || !string.IsNullOrEmpty(resource.Query) || !string.IsNullOrEmpty(resource.Fragment))
        {
            throw new InvalidOperationException(
                $"Mcp:ResourceUrl must be this server's MCP endpoint ending in /mcp, without a trailing slash, not \"{options.ResourceUrl}\".");
        }
    }

    private static Uri AbsoluteUrl(string setting, string value, bool requireHttps)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var url) || (url.Scheme != Uri.UriSchemeHttps && url.Scheme != Uri.UriSchemeHttp))
        {
            throw new InvalidOperationException($"{setting} must be an absolute http(s) URL, not \"{value}\".");
        }
        if (requireHttps && url.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException($"{setting} must use HTTPS outside local development, not \"{value}\".");
        }
        return url;
    }

    /// <summary>The caller's Fiszki user id, from the validated token's subject.</summary>
    public static Guid CallerId(this ClaimsPrincipal principal) =>
        Guid.Parse(principal.FindFirstValue("sub") ?? throw new InvalidOperationException("The request is not authenticated."));

    private static async Task RequireActiveUserAsync(TokenValidatedContext context)
    {
        if (!Guid.TryParse(context.Principal?.FindFirstValue("sub"), out var userId))
        {
            Log.McpAccessRefused(LoggerOf(context.HttpContext), AccessRefusal.NoValidSubject, null);
            context.Fail("The access token has no valid subject.");
            return;
        }

        var users = context.HttpContext.RequestServices.GetRequiredService<IUserService>();
        var isActive = await users.IsActiveAsync(userId, context.HttpContext.RequestAborted);
        if (!isActive)
        {
            Log.McpAccessRefused(LoggerOf(context.HttpContext), AccessRefusal.InactiveAccount, userId);
            context.Fail("The access token's user does not exist or is inactive.");
        }
    }

    private static ILogger LoggerOf(HttpContext context) =>
        context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(McpAuthenticationSetup).FullName!);

    /// <summary>Why a valid token was not accepted; the names are part of the event (design D2).</summary>
    private enum AccessRefusal { NoValidSubject, InactiveAccount }

    /// <summary>Log events of the MCP server (6000 range; change add-application-logging, design D4 and D7).</summary>
    private static partial class Log
    {
        [LoggerMessage(EventId = 6001, Level = LogLevel.Warning, Message = "An MCP access token was rejected: {Reason}")]
        public static partial void McpTokenRejected(ILogger logger, string reason);

        [LoggerMessage(EventId = 6002, Level = LogLevel.Warning,
            Message = "An MCP request with a valid token was refused: {Reason} (user {UserId})")]
        public static partial void McpAccessRefused(ILogger logger, AccessRefusal reason, Guid? userId);

        [LoggerMessage(EventId = 6008, Level = LogLevel.Debug, Message = "An MCP request came without an access token")]
        public static partial void McpTokenMissing(ILogger logger);
    }
}
