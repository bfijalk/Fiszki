using System.Collections.Immutable;
using System.Security.Claims;
using Fiszki.Services.Exceptions;
using Fiszki.Services.Interfaces;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Fiszki.OAuth.Endpoints;

/// <summary>
/// The authorization endpoint after OpenIddict has validated the request (passthrough mode): sign-in,
/// consent, and the code (spec oauth-authorization; design D3, D6 and D7).
/// </summary>
public static class AuthorizationEndpoint
{
    public const string ConsentPath = "/oauth/consent";
    public const string ConsentField = "consent";
    public const string Allow = "allow";
    public const string Deny = "deny";

    public static async Task<IResult> HandleAsync(
        HttpContext httpContext,
        IOpenIddictApplicationManager applications,
        IOpenIddictAuthorizationManager authorizations,
        IUserService users,
        IAntiforgery antiforgery,
        IOptions<OAuthOptions> options)
    {
        var request = httpContext.GetOpenIddictServerRequest()
            ?? throw new InvalidOperationException("The OpenIddict authorization request cannot be retrieved.");

        // Only the OAuth sign-in cookie counts; a web app login does not skip the sign-in (design D3).
        var signIn = await httpContext.AuthenticateAsync(OAuthSignIn.Scheme);
        var userId = signIn.Succeeded ? await ActiveUserIdAsync(signIn.Principal, users) : null;
        if (userId is null)
        {
            if (request.HasPromptValue(PromptValues.None))
            {
                return Forbid(Errors.LoginRequired, "The user is not signed in.");
            }

            if (signIn.Succeeded)
            {
                // The account was removed or deactivated since the sign-in.
                await httpContext.SignOutAsync(OAuthSignIn.Scheme);
            }

            return Results.Challenge(
                new AuthenticationProperties { RedirectUri = CurrentAuthorizationRequestUrl(httpContext, request) },
                new[] { OAuthSignIn.Scheme });
        }

        var application = await applications.FindByClientIdAsync(request.ClientId!)
            ?? throw new InvalidOperationException("The client application was validated earlier and must exist.");
        var applicationId = await applications.GetIdAsync(application);
        var requestedScopes = request.GetScopes();
        var subject = userId.Value.ToString();

        // The consent form posts back here with the original request (spec "Consent page").
        if (HttpMethods.IsPost(httpContext.Request.Method) && httpContext.Request.HasFormContentType
            && httpContext.Request.Form.TryGetValue(ConsentField, out var decision))
        {
            if (!await antiforgery.IsRequestValidAsync(httpContext))
            {
                return Results.BadRequest("The consent form expired. Start the connection again from the app.");
            }

            if (decision == Deny)
            {
                return Forbid(Errors.AccessDenied, "The user denied the request.");
            }

            if (decision == Allow)
            {
                var principal = CreatePrincipal(subject, requestedScopes, Resources(request, options.Value));
                var authorization = await authorizations.CreateAsync(
                    principal, subject, applicationId!, AuthorizationTypes.Permanent, principal.GetScopes());
                principal.SetAuthorizationId(await authorizations.GetIdAsync(authorization));
                return SignIn(principal);
            }
        }

        // Remembered consent: a valid permanent authorization covering every requested scope.
        await foreach (var existing in authorizations.FindAsync(
                           subject, applicationId!, Statuses.Valid, AuthorizationTypes.Permanent, requestedScopes))
        {
            var principal = CreatePrincipal(subject, requestedScopes, Resources(request, options.Value));
            principal.SetAuthorizationId(await authorizations.GetIdAsync(existing));
            return SignIn(principal);
        }

        if (request.HasPromptValue(PromptValues.None))
        {
            return Forbid(Errors.ConsentRequired, "The user has not allowed this app yet.");
        }

        return Results.Redirect(QueryHelpers.AddQueryString(ConsentPath, "ReturnUrl", CurrentAuthorizationRequestUrl(httpContext, request)));
    }

    /// <summary>The signed-in user's id, or null when the account no longer exists or is inactive.</summary>
    private static async Task<Guid?> ActiveUserIdAsync(ClaimsPrincipal? principal, IUserService users)
    {
        if (!Guid.TryParse(principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id))
        {
            return null;
        }

        try
        {
            var user = await users.GetByIdAsync(id);
            return user.IsActive ? id : null;
        }
        catch (DomainNotFoundException)
        {
            return null;
        }
    }

    /// <summary>The requested resource, or the MCP server when the request names none (design D6).</summary>
    private static ImmutableArray<string> Resources(OpenIddictRequest request, OAuthOptions options)
    {
        var requested = request.GetResources();
        if (!requested.IsDefaultOrEmpty)
        {
            return requested;
        }

        return options.Resources.Count > 0 ? ImmutableArray.Create(options.Resources[0]) : ImmutableArray<string>.Empty;
    }

    /// <summary>Only the user id and the granted scopes; never the email (spec "Access token content and lifetime").</summary>
    private static ClaimsPrincipal CreatePrincipal(string subject, ImmutableArray<string> scopes, ImmutableArray<string> resources)
    {
        var identity = new ClaimsIdentity(TokenValidationParameters.DefaultAuthenticationType, Claims.Name, Claims.Role);
        identity.SetClaim(Claims.Subject, subject);
        identity.SetScopes(scopes);
        identity.SetResources(resources);
        identity.SetDestinations(_ => new[] { Destinations.AccessToken });
        return new ClaimsPrincipal(identity);
    }

    private static IResult SignIn(ClaimsPrincipal principal) =>
        Results.SignIn(principal, properties: null, OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);

    /// <summary>OpenIddict sends the error back to the client's validated redirect address.</summary>
    private static IResult Forbid(string error, string description) =>
        Results.Forbid(
            new AuthenticationProperties(new Dictionary<string, string?>
            {
                [OpenIddictServerAspNetCoreConstants.Properties.Error] = error,
                [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = description,
            }),
            new[] { OpenIddictServerAspNetCoreDefaults.AuthenticationScheme });

    /// <summary>The authorization request as a GET address, so the user comes back to it after sign-in.</summary>
    public static string CurrentAuthorizationRequestUrl(HttpContext httpContext, OpenIddictRequest request)
    {
        // A parameter may repeat (resource), so every value of every parameter is kept. The consent
        // form's own fields are not part of the authorization request.
        var parameters = request.GetParameters()
            .Where(p => p.Key is not ConsentField and not "__RequestVerificationToken")
            .SelectMany(p => ((Microsoft.Extensions.Primitives.StringValues)p.Value)
                .Where(v => v is not null)
                .Select(v => KeyValuePair.Create(p.Key, v)));
        return httpContext.Request.PathBase + "/" + OAuthServerSetup.AuthorizationEndpoint + QueryString.Create(parameters);
    }
}
