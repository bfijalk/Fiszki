using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;

namespace Fiszki.OAuth;

/// <summary>
/// Creates or updates the clients listed in <c>OAuth:PreRegisteredClients</c> when the app starts.
/// Used in Development and Test for a loopback test client; the list is empty in production.
/// </summary>
public sealed partial class PreRegisteredClientsSeeder : IHostedService
{
    private readonly IServiceProvider _services;
    private readonly IOptions<OAuthOptions> _options;
    private readonly ILogger<PreRegisteredClientsSeeder> _logger;

    public PreRegisteredClientsSeeder(IServiceProvider services, IOptions<OAuthOptions> options, ILogger<PreRegisteredClientsSeeder> logger)
    {
        _services = services;
        _options = options;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var clients = _options.Value.PreRegisteredClients;
        if (clients.Count == 0)
        {
            return;
        }

        await using var scope = _services.CreateAsyncScope();
        var applications = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        foreach (var client in clients)
        {
            var descriptor = OAuthClientDescriptors.Create(client.ClientId, client.DisplayName, client.RedirectUris);
            try
            {
                await OAuthClientDescriptors.UpsertAsync(applications, descriptor, cancellationToken);
                Log.PreRegisteredClientReady(_logger, client.ClientId);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Typically a local database without the OpenIddict tables. The website still works; only
                // the OAuth flow does not until the migration is applied.
                Log.PreRegisteredClientFailed(_logger, ex, client.ClientId);
                return;
            }
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Startup events (1000 range; change add-application-logging, design D7).</summary>
    private static partial class Log
    {
        [LoggerMessage(EventId = 1012, Level = LogLevel.Information, Message = "Pre-registered OAuth client {ClientId} is ready.")]
        public static partial void PreRegisteredClientReady(ILogger logger, string clientId);

        [LoggerMessage(EventId = 1013, Level = LogLevel.Error,
            Message = "Pre-registered OAuth client {ClientId} could not be stored. Apply the AddOpenIddict migration (docs/migrations/20261203142455_AddOpenIddict.sql) to this database.")]
        public static partial void PreRegisteredClientFailed(ILogger logger, Exception exception, string clientId);
    }
}
