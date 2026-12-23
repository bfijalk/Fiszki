using Fiszki.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Fiszki.Services.Hosting;

/// <summary>How long and how often the start check tries to reach the database.</summary>
public sealed class DatabaseStartupCheckOptions
{
    /// <summary>How long the check keeps trying before it reports the database as unreachable.</summary>
    public TimeSpan Window { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>The wait after the first failed attempt; it doubles after each further one.</summary>
    public TimeSpan FirstDelay { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>The longest wait between two attempts.</summary>
    public TimeSpan MaxDelay { get; set; } = TimeSpan.FromSeconds(15);
}

/// <summary>One attempt to connect to the database.</summary>
public interface IDatabaseProbe
{
    Task<bool> CanConnectAsync(CancellationToken ct);
}

/// <summary>Connects through the application's <see cref="FiszkiDbContext"/>, in a scope of its own.</summary>
internal sealed class FiszkiDatabaseProbe(IServiceScopeFactory scopes) : IDatabaseProbe
{
    public async Task<bool> CanConnectAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FiszkiDbContext>();
        return await db.Database.CanConnectAsync(ct);
    }
}

/// <summary>
/// Checks the database after the application has started, so that neither host waits for it before answering
/// requests (spec observability, "Start does not wait for the database"; change move-database-to-azure-sql, design
/// D5). It retries with a growing delay and logs <c>DatabaseReachable</c> at the first success, or
/// <c>DatabaseUnreachable</c> once when the window is over. Starting right away also wakes a database that has been
/// idle while the first visitor is still on a page that does not need it.
/// </summary>
public sealed class DatabaseStartupCheck(
    IDatabaseProbe probe,
    IHostApplicationLifetime lifetime,
    IOptions<DatabaseStartupCheckOptions> options,
    TimeProvider time,
    ILogger<DatabaseStartupCheck> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!await WaitForStartAsync(stoppingToken))
        {
            return;
        }

        var settings = options.Value;
        var deadline = time.GetUtcNow() + settings.Window;
        var delay = settings.FirstDelay;
        while (!stoppingToken.IsCancellationRequested)
        {
            if (await TryConnectAsync(stoppingToken))
            {
                StartupLog.DatabaseReachable(logger);
                return;
            }

            var left = deadline - time.GetUtcNow();
            if (left <= TimeSpan.Zero)
            {
                StartupLog.DatabaseUnreachable(logger);
                return;
            }

            try
            {
                await Task.Delay(delay < left ? delay : left, time, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            delay = TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, settings.MaxDelay.Ticks));
        }
    }

    private async Task<bool> TryConnectAsync(CancellationToken ct)
    {
        try
        {
            return await probe.CanConnectAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // An attempt that throws counts as a failed one; the result is logged when the window is over.
            return false;
        }
    }

    // Waits until the server listens, so the check never delays the start itself.
    private async Task<bool> WaitForStartAsync(CancellationToken stoppingToken)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var onStarted = lifetime.ApplicationStarted.Register(() => started.TrySetResult());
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
}

public static class DatabaseStartupCheckRegistration
{
    /// <summary>
    /// Registers the start check of the database (design D5). Each host calls it outside test mode, after it has
    /// registered <see cref="FiszkiDbContext"/>.
    /// </summary>
    public static IServiceCollection AddDatabaseStartupCheck(this IServiceCollection services)
    {
        services.AddOptions<DatabaseStartupCheckOptions>();
        services.AddSingleton<IDatabaseProbe, FiszkiDatabaseProbe>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddHostedService<DatabaseStartupCheck>();
        return services;
    }
}
