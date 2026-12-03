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
public static class TokenEndpoint
{
    public static async Task<IResult> HandleAsync(HttpContext httpContext, IUserService users)
    {
        var request = httpContext.GetOpenIddictServerRequest()
            ?? throw new InvalidOperationException("The OpenIddict token request cannot be retrieved.");

        if (!request.IsAuthorizationCodeGrantType() && !request.IsRefreshTokenGrantType())
        {
            throw new InvalidOperationException("Only the code and refresh grants are enabled.");
        }

        // The principal stored in the code or refresh token; OpenIddict has already checked that the token
        // and its authorization are still valid.
        var result = await httpContext.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        var subject = result.Principal?.GetClaim(Claims.Subject);
        if (!Guid.TryParse(subject, out var userId) || !await IsActiveAsync(users, userId))
        {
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
}
