using OpenIddict.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace Fiszki.OAuth.Handlers;

/// <summary>
/// Logs every error response of the authorization, token and revocation endpoints, including those OpenIddict
/// produces itself before Fiszki's endpoint code runs (spec observability, "OAuth decisions are logged"; change
/// add-application-logging, design D3). Only the endpoint, the client id and the error code: never
/// <c>error_description</c>, <c>error_uri</c> or another request parameter. A user's decision and an unanswerable
/// silent request are Information, every other error a Warning.
/// </summary>
public sealed partial class LogOAuthErrorResponses :
    IOpenIddictServerHandler<ApplyAuthorizationResponseContext>,
    IOpenIddictServerHandler<ApplyTokenResponseContext>,
    IOpenIddictServerHandler<ApplyRevocationResponseContext>
{
    /// <summary>Before OpenIddict writes the response; the handler only reads it.</summary>
    public static readonly int Order = int.MinValue + 100_000;

    private static readonly HashSet<string> ExpectedErrors =
        new(StringComparer.Ordinal) { Errors.AccessDenied, Errors.LoginRequired, Errors.ConsentRequired };

    private readonly ILogger<LogOAuthErrorResponses> _logger;

    public LogOAuthErrorResponses(ILogger<LogOAuthErrorResponses> logger) => _logger = logger;

    // The error the client receives, which can differ from the one OpenIddict met internally (an unreadable code is
    // an invalid_token inside, an invalid_grant in the response).
    public ValueTask HandleAsync(ApplyAuthorizationResponseContext context) =>
        Handle("authorization", context.Request?.ClientId, context.Response?.Error ?? context.Error);

    public ValueTask HandleAsync(ApplyTokenResponseContext context) =>
        Handle("token", context.Request?.ClientId, context.Response?.Error ?? context.Error);

    public ValueTask HandleAsync(ApplyRevocationResponseContext context) =>
        Handle("revocation", context.Request?.ClientId, context.Response?.Error ?? context.Error);

    private ValueTask Handle(string endpoint, string? clientId, string? error)
    {
        if (string.IsNullOrEmpty(error))
        {
            return ValueTask.CompletedTask;
        }

        var level = ExpectedErrors.Contains(error) ? LogLevel.Information : LogLevel.Warning;
        Log.OAuthErrorReturned(_logger, level, endpoint, clientId, error);
        return ValueTask.CompletedTask;
    }

    /// <summary>One event at two levels: the level is an argument of the method (design D3).</summary>
    private static partial class Log
    {
        [LoggerMessage(EventId = 5001, Message = "The {Endpoint} endpoint answered client {ClientId} with the error {Error}")]
        public static partial void OAuthErrorReturned(ILogger logger, LogLevel level, string endpoint, string? clientId,
            string error);
    }
}
