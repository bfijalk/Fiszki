using Fiszki.Services.Commands;
using Fiszki.Services.Models.Generation;

namespace Fiszki.Services.Interfaces;

/// <summary>
/// Asks a model for flashcard proposals (design D6): OpenRouter, or the fake model in test mode. Failures are
/// thrown, never replaced by sample cards (spec ai-generation-availability, "Failed generation shows an error").
/// </summary>
public interface IFlashcardProposalGenerator
{
    /// <summary>
    /// Returns each proposal as soon as the model has written it completely (change
    /// refresh-generate-page-with-live-progress, design D3). A failure is thrown after the proposals that arrived
    /// before it; an answer cut short by its token limit throws
    /// <see cref="Fiszki.Services.Exceptions.AiAnswerCutShortException"/>. Cancelling stops the model.
    /// </summary>
    /// <param name="command">What to generate.</param>
    /// <param name="apiKey">The OpenRouter key resolved for the user; the fake model accepts none.</param>
    IAsyncEnumerable<FlashcardProposalDto> StreamAsync(StartGenerationCommand command, string? apiKey, CancellationToken ct = default);
}
