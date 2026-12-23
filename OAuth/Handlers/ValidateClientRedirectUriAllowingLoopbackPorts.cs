using Fiszki.OAuth.ClientMetadata;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace Fiszki.OAuth.Handlers;

/// <summary>
/// Replaces OpenIddict's exact redirect address check on the authorization endpoint: the match stays exact,
/// except that the port of a loopback address is ignored (RFC 8252 section 7.3; spec oauth-authorization,
/// "Redirect address rules"; design D5). Desktop clients such as Claude Code use a random local port.
/// </summary>
public sealed partial class ValidateClientRedirectUriAllowingLoopbackPorts : IOpenIddictServerHandler<ValidateAuthorizationRequestContext>
{
    /// <summary>Takes the place of the built-in handler it replaces.</summary>
    public static readonly OpenIddictServerHandlerDescriptor Replaced =
        OpenIddictServerHandlers.Authentication.ValidateClientRedirectUri.Descriptor;

    private readonly IOpenIddictApplicationManager _applications;
    private readonly ILogger<ValidateClientRedirectUriAllowingLoopbackPorts> _logger;

    public ValidateClientRedirectUriAllowingLoopbackPorts(IOpenIddictApplicationManager applications,
        ILogger<ValidateClientRedirectUriAllowingLoopbackPorts> logger)
    {
        _applications = applications;
        _logger = logger;
    }

    public async ValueTask HandleAsync(ValidateAuthorizationRequestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var redirectUri = context.RedirectUri ?? context.Request.RedirectUri;
        if (string.IsNullOrEmpty(redirectUri))
        {
            Log.RedirectUriRefused(_logger, context.ClientId, RedirectUriRefusal.Missing);
            context.Reject(error: Errors.InvalidRequest, description: "The 'redirect_uri' parameter is required.");
            return;
        }

        var application = await _applications.FindByClientIdAsync(context.ClientId!, context.CancellationToken)
            ?? throw new InvalidOperationException("The client application was validated earlier and must exist.");

        var declared = await _applications.GetRedirectUrisAsync(application, context.CancellationToken);
        if (!RedirectUriRules.Matches(redirectUri, declared))
        {
            // Not validated, so OpenIddict answers on its own page and never redirects there. The address is a query
            // value, so it is not logged (spec observability, "No credentials or user content in logs").
            Log.RedirectUriRefused(_logger, context.ClientId, RedirectUriRefusal.NotRegistered);
            context.Reject(
                error: Errors.InvalidRequest,
                description: "The specified 'redirect_uri' is not valid for this client application.");
        }
    }

    private enum RedirectUriRefusal { Missing, NotRegistered }

    /// <summary>Log events of OAuth (5000 range; change add-application-logging, design D7).</summary>
    private static partial class Log
    {
        [LoggerMessage(EventId = 5008, Level = LogLevel.Information,
            Message = "The redirect address of client {ClientId} was refused: {Reason}")]
        public static partial void RedirectUriRefused(ILogger logger, string? clientId, RedirectUriRefusal reason);
    }
}
