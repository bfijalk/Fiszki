using System.Runtime.CompilerServices;
using Fiszki.Services.Commands;
using Fiszki.Services.Interfaces;
using Fiszki.Services.Models.Generation;
using Fiszki.Services.Models.OpenRouter;
using Microsoft.Extensions.Options;

namespace Fiszki.Services.Services.AiGeneration;

/// <summary>
/// The fake model of the website's test mode (spec ai-generation-availability, "Fake AI model in test mode"; design
/// D6): returns the requested number of complete cards without contacting OpenRouter, so the browser tests run
/// offline and free. It returns them one at a time with a short pause, as a streamed answer arrives, so that the
/// progress and Cancel can be seen and tested (change refresh-generate-page-with-live-progress, design D3).
/// </summary>
public sealed class FakeFlashcardProposalGenerator : IFlashcardProposalGenerator
{
    private readonly TimeSpan _cardDelay;

    public FakeFlashcardProposalGenerator(IOptions<OpenRouterOptions> options)
    {
        _cardDelay = options.Value.FakeModelCardDelay < TimeSpan.Zero ? TimeSpan.Zero : options.Value.FakeModelCardDelay;
    }

    public async IAsyncEnumerable<FlashcardProposalDto> StreamAsync(
        StartGenerationCommand command, string? apiKey, [EnumeratorCancellation] CancellationToken ct = default)
    {
        for (var n = 1; n <= command.MaxCards; n++)
        {
            if (_cardDelay > TimeSpan.Zero)
            {
                await Task.Delay(_cardDelay, ct);
            }
            ct.ThrowIfCancellationRequested();

            yield return new FlashcardProposalDto(Guid.NewGuid(), $"Test card {n}", $"Test answer {n}", $"Test example {n}", null);
        }
    }
}
