using Fiszki.Services.Models.AiGeneration;

namespace Fiszki.Services.Interfaces;

/// <summary>
/// Decides which OpenRouter key a user's generation uses and whether AI generation is available to them
/// (spec ai-generation-availability; design D3).
/// </summary>
public interface IAiGenerationAvailability
{
    /// <summary>The state of the key used for the user, and whose key it is.</summary>
    Task<AiAvailability> GetAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// The key used for the user: their own key when saved and readable, otherwise the application's key,
    /// otherwise none. A rejected own key is still the user's key: the application's key never replaces it.
    /// </summary>
    Task<ResolvedAiKey> ResolveKeyAsync(Guid userId, CancellationToken ct = default);

    /// <summary>The state of a key, from the remembered state or, when there is none, a new check with OpenRouter.</summary>
    Task<AiKeyState> GetKeyStateAsync(string key, CancellationToken ct = default);

    /// <summary>Checks a key with OpenRouter now, ignoring and then replacing the remembered state.</summary>
    Task<AiKeyState> CheckKeyNowAsync(string key, CancellationToken ct = default);

    /// <summary>Updates the remembered state of a key after OpenRouter refused a generation request with it.</summary>
    void Report(string key, AiCallRefusal refusal);
}
