using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;

namespace Fiszki.OAuth;

/// <summary>
/// Creates or updates the clients listed in <c>OAuth:PreRegisteredClients</c> when the app starts.
/// Used in Development and Test for a loopback test client; the list is empty in production.
/// Outside test mode it runs in the background once the website listens, so the start never waits for the database;
/// in test mode it runs before the start, because the tests use the test client on their first request (change
/// move-database-to-azure-sql, design D5).
/// </summary>
public sealed partial class PreRegisteredClientsSeeder : BackgroundService
{
    private readonly IServiceProvider _services;
    private readonly IOptions<OAuthOptions> _options;
    private readonly IHostApplicationLifetime _lifetime;
    private readonly ILogger<PreRegisteredClientsSeeder> _logger;
    private readonly bool _beforeStart;

    public PreRegisteredClientsSeeder(
        IServiceProvider services,
        IOptions<OAuthOptions> options,
        IHostApplicationLifetime lifetime,
        ILogger<PreRegisteredClientsSeeder> logger,
        bool beforeStart)
    {
        _services = services;
        _options = options;
        _lifetime = lifetime;
        _logger = logger;
        _beforeStart = beforeStart;
    }

    public override Task StartAsync(CancellationToken cancellationToken) =>
        _beforeStart ? SeedAsync(cancellationToken) : base.StartAsync(cancellationToken);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (await WaitForStartAsync(stoppingToken))
        {
            await SeedAsync(stoppingToken);
        }
    }

    private async Task SeedAsync(CancellationToken cancellationToken)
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
                // Typically a local database that is not running or has no schema yet: a refused connection is not a
                // transient error, so the retries of design D1 do not cover it. The website still works; only the
                // OAuth flow with this client does not until the next start.
                Log.PreRegisteredClientFailed(_logger, ex, client.ClientId);
                return;
            }
        }
    }

    // Waits until the server listens; false when the app stops first.
    private async Task<bool> WaitForStartAsync(CancellationToken stoppingToken)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var onStarted = _lifetime.ApplicationStarted.Register(() => started.TrySetResult());
        using var onStopping = stoppingToken.Register(() => started.TrySetCanceled());
        try
        {
            await started.Task;
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>Startup events (1000 range; change add-application-logging, design D7).</summary>
    private static partial class Log
    {
        [LoggerMessage(EventId = 1012, Level = LogLevel.Information, Message = "Pre-registered OAuth client {ClientId} is ready.")]
        public static partial void PreRegisteredClientReady(ILogger logger, string clientId);

        [LoggerMessage(EventId = 1013, Level = LogLevel.Error,
            Message = "Pre-registered OAuth client {ClientId} could not be stored. Check that the database can be reached and that its schema was created with the migrations (docs/migrations/20261223132210_InitialCreate.sql); the client is stored at the next start.")]
        public static partial void PreRegisteredClientFailed(ILogger logger, Exception exception, string clientId);
    }
}
