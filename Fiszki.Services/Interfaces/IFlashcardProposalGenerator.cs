using Fiszki.Services.Commands;
using Fiszki.Services.Models.Generation;

namespace Fiszki.Services.Interfaces;

/// <summary>
/// Asks a model for flashcard proposals (design D6): OpenRouter, or the fake model in test mode. Failures are
/// thrown, never replaced by sample cards (spec ai-generation-availability, "Failed generation shows an error").
/// </summary>
public interface IFlashcardProposalGenerator
{
    /// <param name="command">What to generate.</param>
    /// <param name="apiKey">The OpenRouter key resolved for the user; the fake model accepts none.</param>
    Task<IReadOnlyList<FlashcardProposalDto>> GenerateAsync(StartGenerationCommand command, string? apiKey, CancellationToken ct = default);
}
