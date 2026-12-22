using Fiszki.Services.Commands;
using Fiszki.Services.Interfaces;
using Fiszki.Services.Models.Generation;

namespace Fiszki.Services.Services.AiGeneration;

/// <summary>
/// The fake model of the website's test mode (spec ai-generation-availability, "Fake AI model in test mode"; design
/// D6): returns the requested number of complete cards without contacting OpenRouter, so the browser tests run
/// offline and free.
/// </summary>
public sealed class FakeFlashcardProposalGenerator : IFlashcardProposalGenerator
{
    public Task<IReadOnlyList<FlashcardProposalDto>> GenerateAsync(
        StartGenerationCommand command, string? apiKey, CancellationToken ct = default)
    {
        IReadOnlyList<FlashcardProposalDto> proposals = Enumerable.Range(1, command.MaxCards)
            .Select(n => new FlashcardProposalDto(Guid.NewGuid(), $"Test card {n}", $"Test answer {n}", $"Test example {n}", null))
            .ToList();
        return Task.FromResult(proposals);
    }
}
