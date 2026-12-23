using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Fiszki.Services.Models.OpenRouter;

namespace Fiszki.Services.Services.OpenRouter;

/// <summary>
/// Simple semaphore-based rate limiter for OpenRouter API calls (MVP version)
/// </summary>
public sealed partial class SemaphoreRateLimiter : IDisposable
{
    private readonly SemaphoreSlim _semaphore;
    private readonly ILogger<SemaphoreRateLimiter> _logger;
    private readonly OpenRouterOptions _options;
    private volatile bool _disposed;

    public SemaphoreRateLimiter(
        IOptions<OpenRouterOptions> options,
        ILogger<SemaphoreRateLimiter> logger)
    {
        _options = options.Value;
        _logger = logger;
        _semaphore = new SemaphoreSlim(_options.MaxConcurrentRequests, _options.MaxConcurrentRequests);
    }

    public int AvailableTokens => _semaphore.CurrentCount;

    public async Task<bool> TryAcquireAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        
        try
        {
            var acquired = await _semaphore.WaitAsync(0, cancellationToken);
            if (acquired)
            {
                Log.RateLimitTokenAcquired(_logger, AvailableTokens, _options.MaxConcurrentRequests);
            }
            else
            {
                Log.RateLimitExceeded(_logger, AvailableTokens, _options.MaxConcurrentRequests);
            }
            return acquired;
        }
        catch (OperationCanceledException)
        {
            Log.RateLimitAcquisitionCancelled(_logger);
            return false;
        }
    }

    public void Release()
    {
        ThrowIfDisposed();
        
        try
        {
            _semaphore.Release();
            Log.RateLimitTokenReleased(_logger, AvailableTokens, _options.MaxConcurrentRequests);
        }
        catch (SemaphoreFullException)
        {
            Log.RateLimitOverReleased(_logger);
        }
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(SemaphoreRateLimiter));
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _semaphore.Dispose();
            _disposed = true;
        }
    }

    /// <summary>
    /// Converted as they were, although nothing registers this limiter, so the analyzers stay quiet (change
    /// add-application-logging, design D7; removing the class is a separate change).
    /// </summary>
    private static partial class Log
    {
        [LoggerMessage(EventId = 4024, Level = LogLevel.Debug, Message = "Rate limit token acquired. Available: {Available}/{Total}")]
        public static partial void RateLimitTokenAcquired(ILogger logger, int available, int total);

        [LoggerMessage(EventId = 4025, Level = LogLevel.Warning, Message = "Rate limit exceeded. No tokens available ({Available}/{Total})")]
        public static partial void RateLimitExceeded(ILogger logger, int available, int total);

        [LoggerMessage(EventId = 4026, Level = LogLevel.Debug, Message = "Rate limit acquisition cancelled")]
        public static partial void RateLimitAcquisitionCancelled(ILogger logger);

        [LoggerMessage(EventId = 4027, Level = LogLevel.Debug, Message = "Rate limit token released. Available: {Available}/{Total}")]
        public static partial void RateLimitTokenReleased(ILogger logger, int available, int total);

        [LoggerMessage(EventId = 4028, Level = LogLevel.Error, Message = "Attempted to release more rate limit tokens than were acquired")]
        public static partial void RateLimitOverReleased(ILogger logger);
    }
}
