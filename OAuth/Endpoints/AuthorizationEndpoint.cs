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
public static partial class AuthorizationEndpoint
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
        IOptions<OAuthOptions> options,
        ILoggerFactory loggerFactory)
    {
        var request = httpContext.GetOpenIddictServerRequest()
            ?? throw new InvalidOperationException("The OpenIddict authorization request cannot be retrieved.");
        var logger = loggerFactory.CreateLogger(typeof(AuthorizationEndpoint).FullName!);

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
                Log.AuthorizationRefused(logger, request.ClientId, AuthorizationRefusal.InactiveAccount,
                    SubjectOf(signIn.Principal));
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
                Log.AuthorizationRefused(logger, request.ClientId, AuthorizationRefusal.ConsentFormInvalid, userId);
                return Results.BadRequest("The consent form expired. Start the connection again from the app.");
            }

            if (decision == Deny)
            {
                Log.ConsentDenied(logger, userId.Value, request.ClientId);
                return Forbid(Errors.AccessDenied, "The user denied the request.");
            }

            if (decision == Allow)
            {
                var principal = CreatePrincipal(subject, requestedScopes, Resources(request, options.Value));
                var authorization = await authorizations.CreateAsync(
                    principal, subject, applicationId!, AuthorizationTypes.Permanent, principal.GetScopes());
                principal.SetAuthorizationId(await authorizations.GetIdAsync(authorization));
                var scopes = string.Join(' ', principal.GetScopes());
                Log.ConsentGranted(logger, userId.Value, request.ClientId, scopes);
                Log.AuthorizationCodeIssued(logger, userId.Value, request.ClientId, scopes, false);
                return SignIn(principal);
            }
        }

        // Remembered consent: a valid permanent authorization covering every requested scope.
        await foreach (var existing in authorizations.FindAsync(
                           subject, applicationId!, Statuses.Valid, AuthorizationTypes.Permanent, requestedScopes))
        {
            var principal = CreatePrincipal(subject, requestedScopes, Resources(request, options.Value));
            principal.SetAuthorizationId(await authorizations.GetIdAsync(existing));
            Log.AuthorizationCodeIssued(logger, userId.Value, request.ClientId, string.Join(' ', principal.GetScopes()), true);
            return SignIn(principal);
        }

        if (request.HasPromptValue(PromptValues.None))
        {
            return Forbid(Errors.ConsentRequired, "The user has not allowed this app yet.");
        }

        return Results.Redirect(QueryHelpers.AddQueryString(ConsentPath, "ReturnUrl", CurrentAuthorizationRequestUrl(httpContext, request)));
    }

    /// <summary>The account id of the sign-in cookie, for a log; never its Name claim, which is the email address.</summary>
    private static Guid? SubjectOf(ClaimsPrincipal? principal) =>
        Guid.TryParse(principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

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
        return httpContext.Request.PathBase + "/" + OAuthPaths.AuthorizationEndpoint + QueryString.Create(parameters);
    }

    /// <summary>Why the endpoint refused a request itself; the names are part of the event (design D2).</summary>
    private enum AuthorizationRefusal { InactiveAccount, ConsentFormInvalid }

    /// <summary>
    /// Log events of OAuth (5000 range; change add-application-logging, design D3 and D7). Client ids, account ids
    /// and scope names only: never <c>state</c>, the code challenge, the redirect address or the code.
    /// </summary>
    private static partial class Log
    {
        [LoggerMessage(EventId = 5002, Level = LogLevel.Information,
            Message = "Authorization code issued to client {ClientId} for user {UserId} with scopes {Scopes} (consent remembered: {ConsentRemembered})")]
        public static partial void AuthorizationCodeIssued(ILogger logger, Guid userId, string? clientId, string scopes,
            bool consentRemembered);

        [LoggerMessage(EventId = 5003, Level = LogLevel.Information,
            Message = "User {UserId} allowed client {ClientId} the scopes {Scopes}")]
        public static partial void ConsentGranted(ILogger logger, Guid userId, string? clientId, string scopes);

        [LoggerMessage(EventId = 5004, Level = LogLevel.Information, Message = "User {UserId} denied client {ClientId}")]
        public static partial void ConsentDenied(ILogger logger, Guid userId, string? clientId);

        [LoggerMessage(EventId = 5005, Level = LogLevel.Information,
            Message = "Authorization request of client {ClientId} refused: {Reason} (user {UserId})")]
        public static partial void AuthorizationRefused(ILogger logger, string? clientId, AuthorizationRefusal reason,
            Guid? userId);
    }
}
