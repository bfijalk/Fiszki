using System.Security.Cryptography;
using System.Threading.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using Fiszki.Database;
using Fiszki.OAuth.ClientMetadata;
using Fiszki.OAuth.Handlers;
using OpenIddict.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace Fiszki.OAuth.Setup;

/// <summary>
/// Registers the OpenIddict authorization server that signs MCP hosts in with Fiszki accounts
/// (change add-oauth-authorization-server, design D1, D5 and D6).
/// </summary>
/// <remarks>
/// It wires the endpoints, handlers and services of the other OAuth namespaces together, so it lives in its own
/// namespace above them: they depend on <c>Fiszki.OAuth</c>, and nothing depends on this setup but the app's
/// composition root.
/// </remarks>
public static partial class OAuthServerSetup
{
    public const string AuthorizationRateLimitPolicy = "oauth-authorization";
    public const int AuthorizationRequestsPerMinute = 30;

    public static readonly TimeSpan AccessTokenLifetime = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(30);

    public static WebApplicationBuilder AddFiszkiOAuthServer(this WebApplicationBuilder builder, bool isTestMode)
    {
        var section = builder.Configuration.GetSection(OAuthOptions.SectionName);
        builder.Services.Configure<OAuthOptions>(section);
        var options = section.Get<OAuthOptions>() ?? new OAuthOptions();
        var useEphemeralKeys = builder.Environment.IsDevelopment() || isTestMode;
        var keyStatus = OAuthKeyStatus.Ok;

        builder.Services.AddOpenIddict()
            .AddCore(core => core
                .UseEntityFrameworkCore()
                .UseDbContext<FiszkiDbContext>())
            .AddServer(server =>
            {
                if (!string.IsNullOrWhiteSpace(options.Issuer))
                {
                    server.SetIssuer(new Uri(options.Issuer));
                }

                server.SetAuthorizationEndpointUris(OAuthPaths.AuthorizationEndpoint)
                      .SetTokenEndpointUris(OAuthPaths.TokenEndpoint)
                      .SetRevocationEndpointUris(OAuthPaths.RevocationEndpoint)
                      .SetConfigurationEndpointUris(
                          ".well-known/openid-configuration",
                          ".well-known/oauth-authorization-server");

                // Authorization code with PKCE (S256 only) and refresh tokens; no other grant.
                server.AllowAuthorizationCodeFlow()
                      .AllowRefreshTokenFlow()
                      .RequireProofKeyForCodeExchange();

                server.RegisterScopes(OAuthScopes.LeaderboardRead, OAuthScopes.FlashcardsRead, Scopes.OfflineAccess);

                // RFC 8707: the resource parameter is checked against this list by OpenIddict itself.
                // Clients come from metadata documents and carry no resource permissions (design D6).
                if (options.Resources.Count > 0)
                {
                    server.RegisterResources(options.Resources.ToArray());
                }
                server.IgnoreResourcePermissions();

                // Self-contained JWT access tokens that the MCP server validates with the published keys.
                server.DisableAccessTokenEncryption()
                      .SetAccessTokenLifetime(AccessTokenLifetime)
                      .SetRefreshTokenLifetime(RefreshTokenLifetime)
                      // Strict rotation (spec "Refresh tokens"): a used refresh token is dead at once,
                      // instead of OpenIddict's default 30-second grace period.
                      .SetRefreshTokenReuseLeeway(TimeSpan.Zero);

                server.AddEventHandler<HandleConfigurationRequestContext>(handler => handler
                    .UseSingletonHandler<AttachClientIdMetadataDocumentSupport>()
                    .SetOrder(AttachClientIdMetadataDocumentSupport.Order));

                // Every error response is logged with its endpoint, client id and error code, including the
                // errors OpenIddict produces itself (change add-application-logging, design D3).
                server.AddEventHandler<ApplyAuthorizationResponseContext>(handler => handler
                    .UseSingletonHandler<LogOAuthErrorResponses>()
                    .SetOrder(LogOAuthErrorResponses.Order));
                server.AddEventHandler<ApplyTokenResponseContext>(handler => handler
                    .UseSingletonHandler<LogOAuthErrorResponses>()
                    .SetOrder(LogOAuthErrorResponses.Order));
                server.AddEventHandler<ApplyRevocationResponseContext>(handler => handler
                    .UseSingletonHandler<LogOAuthErrorResponses>()
                    .SetOrder(LogOAuthErrorResponses.Order));

                // Clients identified by a metadata document become OpenIddict applications before
                // OpenIddict validates the client (design D5).
                server.AddEventHandler<ProcessAuthenticationContext>(handler => handler
                    .UseScopedHandler<ResolveMetadataDocumentClient>()
                    .SetOrder(ResolveMetadataDocumentClient.Order));

                // Exact redirect address match, except the port of loopback addresses (RFC 8252).
                server.RemoveEventHandler(ValidateClientRedirectUriAllowingLoopbackPorts.Replaced);
                server.AddEventHandler<ValidateAuthorizationRequestContext>(handler => handler
                    .UseScopedHandler<ValidateClientRedirectUriAllowingLoopbackPorts>()
                    .SetOrder(ValidateClientRedirectUriAllowingLoopbackPorts.Replaced.Order));

                keyStatus = AddKeys(server, options, useEphemeralKeys);

                var aspNetCore = server.UseAspNetCore()
                    .EnableAuthorizationEndpointPassthrough()
                    .EnableTokenEndpointPassthrough();
                if (useEphemeralKeys)
                {
                    aspNetCore.DisableTransportSecurityRequirement();
                }
            });

        // AddServer runs its configuration at once, so the key status is known here.
        builder.Services.AddSingleton(keyStatus);

        // Every new client address creates a row, so authorization requests are limited per address
        // (spec "Authorization request rate limit"). They come from the user's browser, not from one host.
        builder.Services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            // The path only: the caller's address is personal data and the limiter's partition key (design D3).
            limiter.OnRejected = (context, _) =>
            {
                var logger = context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>()
                    .CreateLogger(typeof(OAuthServerSetup).FullName!);
                Log.OAuthRateLimited(logger, context.HttpContext.Request.Path.Value ?? string.Empty);
                return ValueTask.CompletedTask;
            };
            limiter.AddPolicy(AuthorizationRateLimitPolicy, httpContext =>
                RateLimitPartition.GetFixedWindowLimiter(
                    httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = AuthorizationRequestsPerMinute,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                    }));
        });

        builder.Services.AddClientMetadataDocuments();
        builder.Services.AddScoped<ConnectedApps.IConnectedAppsService, ConnectedApps.ConnectedAppsService>();
        // Before the start in test mode, in the background otherwise (change move-database-to-azure-sql, design D5).
        builder.Services.AddHostedService(sp => ActivatorUtilities.CreateInstance<PreRegisteredClientsSeeder>(sp, isTestMode));
        builder.Services.AddAuthentication().AddOAuthSignInCookie(allowInsecureCookie: useEphemeralKeys);

        // Runs after OpenIddict and its ASP.NET Core integration have filled in their defaults,
        // which add client_secret_basic and the openid scope.
        builder.Services.PostConfigure<OpenIddictServerOptions>(o =>
        {
            o.CodeChallengeMethods.Clear();
            o.CodeChallengeMethods.Add(CodeChallengeMethods.Sha256);

            // Every client is public (design D5): no client secret, no client assertion.
            o.ClientAuthenticationMethods.Clear();
            o.ClientAuthenticationMethods.Add(ClientAuthenticationMethods.None);

            // Only the three scopes of the spec "Supported scopes"; this is not an OpenID Connect provider.
            o.Scopes.Remove(Scopes.OpenId);
        });

        return builder;
    }

    /// <summary>Maps the OAuth endpoints that OpenIddict passes through to the app.</summary>
    public static WebApplication MapFiszkiOAuthEndpoints(this WebApplication app)
    {
        // The cast picks the Delegate overload; as a RequestDelegate the returned IResult would be ignored.
        app.MapMethods("/" + OAuthPaths.AuthorizationEndpoint, new[] { HttpMethods.Get, HttpMethods.Post },
                (Delegate)Endpoints.AuthorizationEndpoint.HandleAsync)
            .RequireRateLimiting(AuthorizationRateLimitPolicy)
            .DisableAntiforgery(); // the consent branch validates the token itself; OpenIddict reads the form
        app.MapPost("/" + OAuthPaths.TokenEndpoint, (Delegate)Endpoints.TokenEndpoint.HandleAsync)
            .DisableAntiforgery();
        return app;
    }

    /// <summary>
    /// Development and Test use ephemeral keys. Elsewhere the configured keys are loaded into memory; when
    /// they are missing or unusable, the website must still start (spec "OAuth problems do not take the
    /// website down"), so OAuth gets throwaway keys only to satisfy OpenIddict and is switched off by
    /// <see cref="UseOAuthAvailability"/>. Keys are never generated for real use in production: they must
    /// survive restarts.
    /// </summary>
    private static OAuthKeyStatus AddKeys(OpenIddictServerBuilder server, OAuthOptions options, bool useEphemeralKeys)
    {
        if (useEphemeralKeys)
        {
            // Development and Test: keys live as long as the process (tokens die on restart).
            server.AddEphemeralEncryptionKey().AddEphemeralSigningKey();
            return OAuthKeyStatus.Ok;
        }

        try
        {
            var (signing, encryption) = OAuthKeys.Load(options);
            server.AddSigningKey(signing).AddEncryptionKey(encryption);
            return OAuthKeyStatus.Ok;
        }
        catch (Exception ex)
        {
            // Throwaway keys only to satisfy OpenIddict, which requires an asymmetric signing key; OAuth is
            // switched off, so nothing is ever signed or encrypted with them. The in-memory RSA key uses the
            // same mechanism as the real one (checked on the Free Windows plan on 2026-12-03).
            server.AddEphemeralSigningKey()
                  .AddEncryptionKey(new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32)));
            return new OAuthKeyStatus(false, ex is InvalidOperationException ? ex.Message : ex.GetType().Name + ": " + ex.Message);
        }
    }

    /// <summary>
    /// When the OAuth keys are unusable, answers 503 on every OAuth address and logs why, while the rest of
    /// the website keeps working. Placed before authentication, because OpenIddict handles its endpoints there.
    /// </summary>
    public static WebApplication UseOAuthAvailability(this WebApplication app)
    {
        var status = app.Services.GetRequiredService<OAuthKeyStatus>();
        if (status.Available)
        {
            return app;
        }

        Log.OAuthSwitchedOff(app.Logger, status.Problem);

        app.UseWhen(
            context => IsOAuthAddress(context.Request.Path),
            branch => branch.Run(async context =>
            {
                Log.OAuthUnavailableRequest(app.Logger, context.Request.Path.Value ?? string.Empty);
                context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                context.Response.Headers.RetryAfter = "3600";
                await context.Response.WriteAsync("Connecting apps to Fiszki is temporarily unavailable.");
            }));
        return app;
    }

    public static bool IsOAuthAddress(PathString path) =>
        path.StartsWithSegments("/connect")
        || path.StartsWithSegments("/oauth")
        || path.StartsWithSegments("/.well-known/oauth-authorization-server")
        || path.StartsWithSegments("/.well-known/openid-configuration")
        || path.StartsWithSegments("/.well-known/jwks");

    /// <summary>
    /// Outside Development and Test, the OAuth sign-in and consent pages refuse plain HTTP, like OpenIddict
    /// does for its endpoints (spec "HTTPS only"). Placed after HTTPS redirection, which redirects first
    /// when it knows the HTTPS port.
    /// </summary>
    public static WebApplication UseOAuthPagesTransportSecurity(this WebApplication app, bool isTestMode)
    {
        if (app.Environment.IsDevelopment() || isTestMode)
        {
            return app;
        }

        app.UseWhen(
            context => context.Request.Path.StartsWithSegments("/oauth") && !context.Request.IsHttps,
            branch => branch.Run(async context =>
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                await context.Response.WriteAsync("This page is only available over HTTPS.");
            }));
        return app;
    }

    /// <summary>Log events of the OAuth server's setup (change add-application-logging, design D7).</summary>
    private static partial class Log
    {
        /// <summary>The problem names the setting or the kind of failure, never key material.</summary>
        [LoggerMessage(EventId = 1011, Level = LogLevel.Critical,
            Message = "OAuth is switched off: {Problem} The website runs; OAuth addresses answer 503 until the keys are fixed.")]
        public static partial void OAuthSwitchedOff(ILogger logger, string? problem);

        [LoggerMessage(EventId = 5011, Level = LogLevel.Warning, Message = "A request to {Path} was refused by the rate limit")]
        public static partial void OAuthRateLimited(ILogger logger, string path);

        /// <summary>Debug: the reason was logged once at startup (<c>OAuthSwitchedOff</c>).</summary>
        [LoggerMessage(EventId = 5017, Level = LogLevel.Debug, Message = "A request to {Path} got 503: OAuth is switched off")]
        public static partial void OAuthUnavailableRequest(ILogger logger, string path);
    }
}
