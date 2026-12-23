using Fiszki.Services.Commands;
using Fiszki.Services.Interfaces;
using Fiszki.Services.Interfaces.OpenRouter;
using Fiszki.Services.Models.Generation;
using Fiszki.Services.Models.OpenRouter;
using Microsoft.Extensions.Logging;

namespace Fiszki.Services.Services.AiGeneration;

/// <summary>
/// Generates flashcard proposals with OpenRouter: the prompt, schema, model and options that generation has always
/// used, now with the key resolved for the user (design D6). OpenRouter's exceptions are not caught here.
/// </summary>
public sealed partial class OpenRouterFlashcardProposalGenerator : IFlashcardProposalGenerator
{
    public const string Model = "openai/gpt-4o-mini";

    private readonly IOpenRouterChatService _openRouter;
    private readonly ILogger<OpenRouterFlashcardProposalGenerator> _logger;

    public OpenRouterFlashcardProposalGenerator(IOpenRouterChatService openRouter, ILogger<OpenRouterFlashcardProposalGenerator> logger)
    {
        _openRouter = openRouter;
        _logger = logger;
    }

    public async Task<IReadOnlyList<FlashcardProposalDto>> GenerateAsync(
        StartGenerationCommand command, string? apiKey, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new ArgumentException("OpenRouter generation needs an API key", nameof(apiKey));
        }

        var session = _openRouter.CreateSession(Model, apiKey);

        var systemPrompt = $"""
            You are an expert in creating educational flashcards for Polish language learning.
            Generate exactly {command.MaxCards} flashcards about the topic: "{command.SourceText}".

            Each flashcard should have:
            - Front: A Polish word, phrase, or question
            - Back: The English translation, definition, or answer
            - Example: A practical example sentence in Polish with English translation

            Focus on practical, commonly used vocabulary and phrases.
            Ensure variety in difficulty levels and content types.
            """;
        _openRouter.SetSystemMessage(session, systemPrompt);

        var userPrompt = $"""
            Create {command.MaxCards} Polish language flashcards about "{command.SourceText}".
            Include a mix of vocabulary, phrases, and practical expressions.
            Make them educational and useful for language learners.
            """;
        _openRouter.AddUserMessage(session, userPrompt);

        var schema = new JsonSchemaDescriptor
        {
            Name = "flashcard_generation_response",
            SchemaObject = new
            {
                type = "object",
                properties = new
                {
                    flashcards = new
                    {
                        type = "array",
                        items = new
                        {
                            type = "object",
                            properties = new
                            {
                                front = new { type = "string", description = "Polish word, phrase or question" },
                                back = new { type = "string", description = "English translation, definition or answer" },
                                example = new { type = "string", description = "Example sentence in Polish with English translation" }
                            },
                            required = new[] { "front", "back", "example" },
                            additionalProperties = false
                        },
                        minItems = 1,
                        maxItems = command.MaxCards
                    }
                },
                required = new[] { "flashcards" },
                additionalProperties = false
            }
        };

        var options = _openRouter.CreateOptions(builder =>
            builder.WithTemperature(0.7)
                   .WithMaxTokens(2000)
                   .WithStructuredSchema(schema));

        var result = await _openRouter.CompleteStructuredAsync<FlashcardGenerationResponse>(session, schema, options, ct);

        var proposals = result.Data.Flashcards.Select(fc => new FlashcardProposalDto(
            Guid.NewGuid(),
            fc.Front,
            fc.Back,
            fc.Example,
            null
        )).ToList();

        // The length of the source text, never the text: it is user content (change add-log-export, design D7).
        Log.ProposalsGenerated(_logger, proposals.Count, command.SourceText.Length);

        return proposals;
    }

    /// <summary>Log events of AI generation (4000 range; change add-log-export, design D5 and D7).</summary>
    private static partial class Log
    {
        /// <summary>Debug: <c>GenerationCompleted</c> of the generation service carries the same at Information.</summary>
        [LoggerMessage(EventId = 4009, Level = LogLevel.Debug,
            Message = "OpenRouter generated {Count} proposals from {SourceLength} characters of source text")]
        public static partial void ProposalsGenerated(ILogger logger, int count, int sourceLength);
    }
}

/// <summary>
/// Response model for structured flashcard generation from OpenRouter
/// </summary>
public class FlashcardGenerationResponse
{
    public required IReadOnlyList<GeneratedFlashcard> Flashcards { get; init; }
}

/// <summary>
/// Individual flashcard generated by OpenRouter
/// </summary>
public class GeneratedFlashcard
{
    public required string Front { get; init; }
    public required string Back { get; init; }
    public required string Example { get; init; }
}
