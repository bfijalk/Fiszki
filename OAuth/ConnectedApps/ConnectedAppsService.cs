using Fiszki.OAuth.ClientMetadata;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Fiszki.OAuth.ConnectedApps;

/// <summary>An app the user has allowed and not disconnected (spec connected-apps).</summary>
/// <param name="ApplicationId">OpenIddict id of the app; what Disconnect takes.</param>
/// <param name="Name">The name the app declared.</param>
/// <param name="Publisher">Domain that serves the app's metadata document; null for a pre-registered app.</param>
/// <param name="Scopes">Every scope the user allowed this app, across its consents.</param>
/// <param name="AllowedAt">When the user last allowed the app.</param>
public sealed record ConnectedApp(string ApplicationId, string Name, string? Publisher, IReadOnlyList<string> Scopes, DateTimeOffset? AllowedAt);

public interface IConnectedAppsService
{
    /// <summary>The apps the user has allowed, newest consent first. Only that user's apps.</summary>
    Task<IReadOnlyList<ConnectedApp>> ListAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Revokes every authorization the user gave the app and every token issued under them. Does nothing
    /// when the user never allowed that app, so another user's app cannot be touched.
    /// </summary>
    Task DisconnectAsync(Guid userId, string applicationId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Disconnects every app the user allowed, as <see cref="DisconnectAsync"/> does for one, and returns how many
    /// apps it disconnected (spec account-settings, "Disconnecting connected apps on password change").
    /// </summary>
    Task<int> DisconnectAllAsync(Guid userId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Lists and revokes a user's consents through the OpenIddict managers, so the Connected apps page never
/// touches OpenIddict itself and the ownership check sits in one place (design D7).
/// </summary>
public sealed partial class ConnectedAppsService : IConnectedAppsService
{
    private readonly IOpenIddictApplicationManager _applications;
    private readonly IOpenIddictAuthorizationManager _authorizations;
    private readonly IOpenIddictTokenManager _tokens;
    private readonly ILogger<ConnectedAppsService> _logger;

    public ConnectedAppsService(
        IOpenIddictApplicationManager applications,
        IOpenIddictAuthorizationManager authorizations,
        IOpenIddictTokenManager tokens,
        ILogger<ConnectedAppsService> logger)
    {
        _applications = applications;
        _authorizations = authorizations;
        _tokens = tokens;
        _logger = logger;
    }

    public async Task<IReadOnlyList<ConnectedApp>> ListAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var byApplication = new Dictionary<string, (HashSet<string> Scopes, DateTimeOffset? AllowedAt)>();
        await foreach (var authorization in ValidConsentsAsync(userId, cancellationToken))
        {
            var applicationId = await _authorizations.GetApplicationIdAsync(authorization, cancellationToken);
            if (applicationId is null) continue;

            var scopes = await _authorizations.GetScopesAsync(authorization, cancellationToken);
            var created = await _authorizations.GetCreationDateAsync(authorization, cancellationToken);
            if (!byApplication.TryGetValue(applicationId, out var entry))
            {
                entry = (new HashSet<string>(StringComparer.Ordinal), created);
            }
            entry.Scopes.UnionWith(scopes);
            byApplication[applicationId] = (entry.Scopes, Latest(entry.AllowedAt, created));
        }

        var result = new List<ConnectedApp>();
        foreach (var (applicationId, entry) in byApplication)
        {
            var application = await _applications.FindByIdAsync(applicationId, cancellationToken);
            if (application is null) continue;

            var clientId = await _applications.GetClientIdAsync(application, cancellationToken);
            var name = await _applications.GetDisplayNameAsync(application, cancellationToken) ?? clientId ?? applicationId;
            var publisher = ClientMetadataDocumentResolver.IsMetadataDocumentClientId(clientId) ? new Uri(clientId!).Host : null;
            var scopes = entry.Scopes.OrderBy(ScopeOrder).ToList();
            result.Add(new ConnectedApp(applicationId, name, publisher, scopes, entry.AllowedAt));
        }

        return result.OrderByDescending(a => a.AllowedAt).ToList();
    }

    public async Task DisconnectAsync(Guid userId, string applicationId, CancellationToken cancellationToken = default)
    {
        var mine = new List<object>();
        await foreach (var authorization in ValidConsentsAsync(userId, cancellationToken))
        {
            if (await _authorizations.GetApplicationIdAsync(authorization, cancellationToken) == applicationId)
            {
                mine.Add(authorization);
            }
        }

        if (mine.Count == 0)
        {
            return; // nothing of this user's to disconnect
        }

        var revokedTokens = 0;
        var complete = true;
        foreach (var authorization in mine)
        {
            var authorizationId = await _authorizations.GetIdAsync(authorization, cancellationToken);
            complete &= await _authorizations.TryRevokeAsync(authorization, cancellationToken);

            // One by one rather than the bulk revoke, which needs ExecuteUpdate (not on the in-memory provider).
            var tokens = new List<object>();
            await foreach (var token in _tokens.FindByAuthorizationIdAsync(authorizationId!, cancellationToken))
            {
                tokens.Add(token);
            }
            foreach (var token in tokens)
            {
                if (await _tokens.TryRevokeAsync(token, cancellationToken))
                {
                    revokedTokens++;
                }
                else
                {
                    complete = false;
                }
            }
        }

        // The client id rather than OpenIddict's internal application id, so the event matches the OAuth events.
        var application = await _applications.FindByIdAsync(applicationId, cancellationToken);
        var clientId = application is null ? null : await _applications.GetClientIdAsync(application, cancellationToken);
        Log.AppDisconnected(_logger, userId, clientId, revokedTokens);
        if (!complete)
        {
            Log.AppRevocationIncomplete(_logger, userId, clientId);
        }
    }

    public async Task<int> DisconnectAllAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var applicationIds = new HashSet<string>(StringComparer.Ordinal);
        await foreach (var authorization in ValidConsentsAsync(userId, cancellationToken))
        {
            if (await _authorizations.GetApplicationIdAsync(authorization, cancellationToken) is { } applicationId)
            {
                applicationIds.Add(applicationId);
            }
        }

        foreach (var applicationId in applicationIds)
        {
            await DisconnectAsync(userId, applicationId, cancellationToken);
        }

        Log.AllAppsDisconnected(_logger, userId, applicationIds.Count);
        return applicationIds.Count;
    }

    /// <summary>The user's permanent consents that are still valid.</summary>
    private async IAsyncEnumerable<object> ValidConsentsAsync(Guid userId, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var authorization in _authorizations.FindBySubjectAsync(userId.ToString(), cancellationToken))
        {
            if (await _authorizations.HasStatusAsync(authorization, Statuses.Valid, cancellationToken)
                && await _authorizations.HasTypeAsync(authorization, AuthorizationTypes.Permanent, cancellationToken))
            {
                yield return authorization;
            }
        }
    }

    private static DateTimeOffset? Latest(DateTimeOffset? a, DateTimeOffset? b) => a is null ? b : b is null ? a : (a > b ? a : b);

    /// <summary>Leaderboard, flashcards, then staying connected; anything else last.</summary>
    private static int ScopeOrder(string scope) => scope switch
    {
        OAuthScopes.LeaderboardRead => 0,
        OAuthScopes.FlashcardsRead => 1,
        Scopes.OfflineAccess => 2,
        _ => 3,
    };

    /// <summary>Log events of connected apps (5000 range; change add-application-logging, design D7).</summary>
    private static partial class Log
    {
        [LoggerMessage(EventId = 5014, Level = LogLevel.Information,
            Message = "User {UserId} disconnected client {ClientId}; {RevokedTokenCount} tokens revoked")]
        public static partial void AppDisconnected(ILogger logger, Guid userId, string? clientId, int revokedTokenCount);

        [LoggerMessage(EventId = 5015, Level = LogLevel.Information, Message = "User {UserId} disconnected all {Count} apps")]
        public static partial void AllAppsDisconnected(ILogger logger, Guid userId, int count);

        [LoggerMessage(EventId = 5016, Level = LogLevel.Warning,
            Message = "Disconnecting client {ClientId} for user {UserId} did not revoke everything")]
        public static partial void AppRevocationIncomplete(ILogger logger, Guid userId, string? clientId);
    }
}
