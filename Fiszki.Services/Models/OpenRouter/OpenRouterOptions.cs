namespace Fiszki.Services.Models.OpenRouter;

/// <summary>
/// Configuration options for the OpenRouter service
/// </summary>
public sealed class OpenRouterOptions
{
    /// <summary>
    /// API key for OpenRouter authentication
    /// </summary>
    public string ApiKey { get; init; } = string.Empty;

    /// <summary>
    /// The 256-bit key, in base64, that encrypts the OpenRouter keys users save on the Account page
    /// (design D7). Without it, saving a personal key is unavailable, except in Development and test mode,
    /// where a temporary key is used. Never logged.
    /// </summary>
    public string? UserKeyEncryptionKey { get; init; }

    /// <summary>
    /// Whether the fake AI model is used. Honored only in the website's test mode (design D6).
    /// </summary>
    public bool UseFakeModel { get; init; }

    /// <summary>
    /// The pause of the fake AI model before each card, so that the progress and Cancel can be seen and tested in test
    /// mode (change refresh-generate-page-with-live-progress, design D3). Zero returns the cards without a pause.
    /// </summary>
    public TimeSpan FakeModelCardDelay { get; init; } = TimeSpan.FromMilliseconds(150);

    /// <summary>
    /// Base URI for OpenRouter API
    /// </summary>
    public Uri? BaseUri { get; init; } = new("https://openrouter.ai/api/v1/");

    /// <summary>
    /// Optional HTTP referer header value
    /// </summary>
    public string? Referer { get; init; }

    /// <summary>
    /// Optional application title for X-Title header
    /// </summary>
    public string? Title { get; init; }

    /// <summary>
    /// Request timeout duration
    /// </summary>
    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Maximum number of concurrent requests
    /// </summary>
    public int MaxConcurrentRequests { get; init; } = 8;

    /// <summary>
    /// How long a streamed answer may go without a new part before it counts as stalled (change
    /// refresh-generate-page-with-live-progress, design D1). <see cref="RequestTimeout"/> bounds only the time until
    /// the answer starts; keep-alive comments do not count as parts.
    /// </summary>
    public TimeSpan StreamIdleTimeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Whether structured response validation is enabled
    /// </summary>
    public bool EnableStructuredValidation { get; init; } = true;

    /// <summary>
    /// Time-to-live for cached model information
    /// </summary>
    public TimeSpan ModelCacheTtl { get; init; } = TimeSpan.FromMinutes(30);
}
