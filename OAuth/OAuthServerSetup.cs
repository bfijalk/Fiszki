using System.Security.Cryptography.X509Certificates;
using System.Threading.RateLimiting;
using Fiszki.Database;
using Fiszki.OAuth.ClientMetadata;
using Fiszki.OAuth.Handlers;
using OpenIddict.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace Fiszki.OAuth;

/// <summary>
/// Registers the OpenIddict authorization server that signs MCP hosts in with Fiszki accounts
/// (change add-oauth-authorization-server, design D1, D5 and D6).
/// </summary>
public static class OAuthServerSetup
{
    public const string AuthorizationEndpoint = "connect/authorize";
    public const string TokenEndpoint = "connect/token";
    public const string RevocationEndpoint = "connect/revoke";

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

                server.SetAuthorizationEndpointUris(AuthorizationEndpoint)
                      .SetTokenEndpointUris(TokenEndpoint)
                      .SetRevocationEndpointUris(RevocationEndpoint)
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

                AddKeys(server, options, useEphemeralKeys);

                var aspNetCore = server.UseAspNetCore()
                    .EnableAuthorizationEndpointPassthrough()
                    .EnableTokenEndpointPassthrough();
                if (useEphemeralKeys)
                {
                    aspNetCore.DisableTransportSecurityRequirement();
                }
            });

        // Every new client address creates a row, so authorization requests are limited per address
        // (spec "Authorization request rate limit"). They come from the user's browser, not from one host.
        builder.Services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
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
        builder.Services.AddHostedService<PreRegisteredClientsSeeder>();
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
        app.MapMethods("/" + AuthorizationEndpoint, new[] { HttpMethods.Get, HttpMethods.Post },
                (Delegate)Endpoints.AuthorizationEndpoint.HandleAsync)
            .RequireRateLimiting(AuthorizationRateLimitPolicy)
            .DisableAntiforgery(); // the consent branch validates the token itself; OpenIddict reads the form
        app.MapPost("/" + TokenEndpoint, (Delegate)Endpoints.TokenEndpoint.HandleAsync)
            .DisableAntiforgery();
        return app;
    }

    private static void AddKeys(OpenIddictServerBuilder server, OAuthOptions options, bool useEphemeralKeys)
    {
        if (useEphemeralKeys)
        {
            // Development and Test: keys live as long as the process (tokens die on restart).
            server.AddEphemeralEncryptionKey().AddEphemeralSigningKey();
            return;
        }

        if (string.IsNullOrWhiteSpace(options.SigningCertificate) || string.IsNullOrWhiteSpace(options.EncryptionCertificate))
        {
            throw new InvalidOperationException(
                "OAuth:SigningCertificate and OAuth:EncryptionCertificate must be configured outside Development and Test. " +
                "Keys must survive restarts, so they are never generated at startup in production.");
        }

        server.AddSigningCertificate(LoadCertificate(options.SigningCertificate, options.SigningCertificatePassword));
        server.AddEncryptionCertificate(LoadCertificate(options.EncryptionCertificate, options.EncryptionCertificatePassword));
    }

    // EphemeralKeySet keeps the private key off disk (Linux and Windows); macOS does not support it.
    private static X509Certificate2 LoadCertificate(string base64Pfx, string? password) =>
        X509CertificateLoader.LoadPkcs12(Convert.FromBase64String(base64Pfx), password,
            OperatingSystem.IsMacOS() ? X509KeyStorageFlags.DefaultKeySet : X509KeyStorageFlags.EphemeralKeySet);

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
}
