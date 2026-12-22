namespace Fiszki.Services.Models.AiGeneration;

/// <summary>The state of the OpenRouter key used for a user (spec ai-generation-availability, "States of a key").</summary>
public enum AiKeyState
{
    /// <summary>No key at all: the user has none and the application has none.</summary>
    NotConfigured,

    /// <summary>OpenRouter does not accept the key: wrong, revoked or expired.</summary>
    Rejected,

    /// <summary>The key or its account cannot pay for requests.</summary>
    NoCredits,

    /// <summary>OpenRouter accepted the key.</summary>
    Available,

    /// <summary>The key could not be checked; AI generation is treated as available (spec "OpenRouter cannot be reached").</summary>
    Unknown
}

/// <summary>Whose key is used for a user (spec "Key used for a user").</summary>
public enum AiKeySource
{
    None,
    User,
    Application
}

/// <summary>Whether a user can generate with AI, and why not.</summary>
public sealed record AiAvailability(AiKeyState State, AiKeySource KeySource)
{
    /// <summary>True when generation may start: the key is available or could not be checked.</summary>
    public bool CanGenerate => State is AiKeyState.Available or AiKeyState.Unknown;
}

/// <summary>
/// The key used for a user. <see cref="OwnKeyUnreadable"/> is true when the user saved a key that can no longer be
/// decrypted; that key is then treated as missing (spec account-settings, "A saved key that can no longer be read").
/// </summary>
public sealed record ResolvedAiKey(string? Key, AiKeySource Source, bool OwnKeyUnreadable)
{
    /// <summary>Never shows the key.</summary>
    public override string ToString() => $"ResolvedAiKey {{ Source = {Source}, OwnKeyUnreadable = {OwnKeyUnreadable} }}";
}

/// <summary>How OpenRouter refused a generation request, as reported back to the key states (design D4).</summary>
public enum AiCallRefusal
{
    /// <summary>HTTP 401: the key is rejected.</summary>
    Unauthorized,

    /// <summary>HTTP 402: no credits.</summary>
    PaymentRequired,

    /// <summary>HTTP 403: possibly moderation of one text; the key's state is forgotten and checked again.</summary>
    Forbidden
}
