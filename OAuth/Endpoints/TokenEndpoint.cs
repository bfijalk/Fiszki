using System.Security.Claims;
using Fiszki.Services.Exceptions;
using Fiszki.Services.Interfaces;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Fiszki.OAuth.Endpoints;

/// <summary>
/// The token endpoint after OpenIddict has validated the code or refresh token (passthrough mode). The
/// user is loaded again on every exchange, so a deactivated account loses access (spec "Refresh tokens").
/// </summary>
public static partial class TokenEndpoint
{
    public static async Task<IResult> HandleAsync(HttpContext httpContext, IUserService users, ILoggerFactory loggerFactory)
    {
        var request = httpContext.GetOpenIddictServerRequest()
            ?? throw new InvalidOperationException("The OpenIddict token request cannot be retrieved.");
        var logger = loggerFactory.CreateLogger(typeof(TokenEndpoint).FullName!);

        if (!request.IsAuthorizationCodeGrantType() && !request.IsRefreshTokenGrantType())
        {
            throw new InvalidOperationException("Only the code and refresh grants are enabled.");
        }

        // The principal stored in the code or refresh token; OpenIddict has already checked that the token
        // and its authorization are still valid.
        var result = await httpContext.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        var subject = result.Principal?.GetClaim(Claims.Subject);
        var hasSubject = Guid.TryParse(subject, out var userId);
        if (!hasSubject || !await IsActiveAsync(users, userId))
        {
            Log.TokenRefused(logger, request.ClientId, request.GrantType,
                hasSubject ? TokenRefusal.InactiveAccount : TokenRefusal.NoValidSubject, hasSubject ? userId : null);
            return Results.Forbid(
                new AuthenticationProperties(new Dictionary<string, string?>
                {
                    [OpenIddictServerAspNetCoreConstants.Properties.Error] = Errors.InvalidGrant,
                    [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = "The account is no longer active.",
                }),
                new[] { OpenIddictServerAspNetCoreDefaults.AuthenticationScheme });
        }

        var identity = new ClaimsIdentity(result.Principal!.Claims, TokenValidationParameters.DefaultAuthenticationType, Claims.Name, Claims.Role);
        identity.SetDestinations(_ => new[] { Destinations.AccessToken });
        Log.TokensIssued(logger, userId, request.ClientId, request.GrantType, string.Join(' ', result.Principal.GetScopes()));
        return Results.SignIn(new ClaimsPrincipal(identity), properties: null, OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    private static async Task<bool> IsActiveAsync(IUserService users, Guid userId)
    {
        try
        {
            return (await users.GetByIdAsync(userId)).IsActive;
        }
        catch (DomainNotFoundException)
        {
            return false;
        }
    }

    /// <summary>Why the endpoint refused a token itself; the names are part of the event (design D2).</summary>
    private enum TokenRefusal { InactiveAccount, NoValidSubject }

    /// <summary>
    /// Log events of OAuth (5000 range; change add-application-logging, design D7). Never the code, the verifier or a
    /// token. Refusals by OpenIddict itself are logged by <c>LogOAuthErrorResponses</c>.
    /// </summary>
    private static partial class Log
    {
        [LoggerMessage(EventId = 5006, Level = LogLevel.Information,
            Message = "Tokens issued to client {ClientId} for user {UserId} by the {GrantType} grant with scopes {Scopes}")]
        public static partial void TokensIssued(ILogger logger, Guid userId, string? clientId, string? grantType,
            string scopes);

        [LoggerMessage(EventId = 5007, Level = LogLevel.Information,
            Message = "Token request of client {ClientId} by the {GrantType} grant refused: {Reason} (user {UserId})")]
        public static partial void TokenRefused(ILogger logger, string? clientId, string? grantType, TokenRefusal reason,
            Guid? userId);
    }
}
