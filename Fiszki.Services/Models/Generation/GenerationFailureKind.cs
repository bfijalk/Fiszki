namespace Fiszki.Services.Models.Generation;

/// <summary>Why a generation job failed (design D5).</summary>
public enum GenerationFailureKind
{
    /// <summary>OpenRouter refused the key as unauthorized; the page shows that AI generation is not available.</summary>
    KeyRejected,

    /// <summary>OpenRouter refused the request for lack of credits; the page shows that AI generation is not available.</summary>
    NoCredits,

    /// <summary>OpenRouter limited the requests.</summary>
    RateLimited,

    /// <summary>
    /// The answer reached its token limit before it was complete (change refresh-generate-page-with-live-progress,
    /// design D4); the cards completed before it are kept.
    /// </summary>
    AnswerCutShort,

    /// <summary>
    /// Anything else: OpenRouter down, a timeout, a forbidden text, a response that cannot be read, an answer that
    /// broke off or stalled.
    /// </summary>
    Other
}
