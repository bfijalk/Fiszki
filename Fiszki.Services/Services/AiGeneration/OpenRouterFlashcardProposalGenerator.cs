using System.Runtime.CompilerServices;
using System.Text.Json;
using Fiszki.Services.Commands;
using Fiszki.Services.Exceptions;
using Fiszki.Services.Exceptions.OpenRouter;
using Fiszki.Services.Interfaces;
using Fiszki.Services.Interfaces.OpenRouter;
using Fiszki.Services.Models.Generation;
using Fiszki.Services.Models.OpenRouter;
using Microsoft.Extensions.Logging;

namespace Fiszki.Services.Services.AiGeneration;

/// <summary>
/// Generates flashcard proposals with OpenRouter: the prompt, schema, model and options that generation has always
/// used, with the key resolved for the user (design D6). The answer is streamed and each card is returned as soon as
/// it is complete (change refresh-generate-page-with-live-progress, design D3). OpenRouter's exceptions are not
/// caught here.
/// </summary>
public sealed partial class OpenRouterFlashcardProposalGenerator : IFlashcardProposalGenerator
{
    public const string Model = "openai/gpt-4o-mini";

    /// <summary>Tokens allowed for the JSON around the cards (change refresh-generate-page-with-live-progress, D3).</summary>
    internal const int EnvelopeTokens = 200;

    /// <summary>Tokens allowed per requested card: a card with its example and the JSON around it, with a margin.</summary>
    internal const int TokensPerCard = 120;

    /// <summary>The answer's token limit for a number of cards, so that a large request is not cut short by it.</summary>
    internal static int MaxTokensFor(int cards) => EnvelopeTokens + TokensPerCard * cards;

    private readonly IOpenRouterChatService _openRouter;
    private readonly ILogger<OpenRouterFlashcardProposalGenerator> _logger;

    public OpenRouterFlashcardProposalGenerator(IOpenRouterChatService openRouter, ILogger<OpenRouterFlashcardProposalGenerator> logger)
    {
        _openRouter = openRouter;
        _logger = logger;
    }

    public async IAsyncEnumerable<FlashcardProposalDto> StreamAsync(
        StartGenerationCommand command, string? apiKey, [EnumeratorCancellation] CancellationToken ct = default)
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
                   .WithMaxTokens(MaxTokensFor(command.MaxCards))
                   .WithStructuredSchema(schema));

        var parser = new FlashcardStreamParser(command.MaxCards);
        string? finishReason = null;
        await foreach (var chunk in _openRouter.StreamAsync(session, options, ct))
        {
            finishReason = chunk.FinishReason ?? finishReason;
            foreach (var card in Read(parser, chunk.TextDelta, schema.Name))
            {
                yield return new FlashcardProposalDto(Guid.NewGuid(), card.Front, card.Back, card.Example, null);
            }
        }

        if (finishReason == "length")
        {
            throw new AiAnswerCutShortException(parser.Count);
        }

        Complete(parser, schema.Name);

        // The length of the source text, never the text: it is user content (change add-log-export, design D7).
        Log.ProposalsGenerated(_logger, parser.Count, command.SourceText.Length);
    }

    /// <summary>The cards a part of the answer completed; a part that cannot be read makes the answer unreadable.</summary>
    private IReadOnlyList<GeneratedFlashcard> Read(FlashcardStreamParser parser, string text, string schemaName)
    {
        try
        {
            return parser.Append(text);
        }
        catch (JsonException ex)
        {
            throw Unreadable(ex, schemaName);
        }
    }

    private void Complete(FlashcardStreamParser parser, string schemaName)
    {
        try
        {
            parser.Complete();
        }
        catch (JsonException ex)
        {
            throw Unreadable(ex, schemaName);
        }
    }

    /// <summary>
    /// A JsonException's message can quote the answer, here the generated flashcards: only where reading stopped goes
    /// on, never the message or the exception itself (change add-log-export, design D7).
    /// </summary>
    private OpenRouterSchemaValidationException Unreadable(JsonException ex, string schemaName)
    {
        Log.StreamedAnswerUnreadable(_logger, schemaName, ex.Path, ex.LineNumber, ex.BytePositionInLine);
        return new OpenRouterSchemaValidationException(
            $"Failed to read the streamed answer according to schema '{schemaName}'",
            new[] { $"The answer does not match the schema at {ex.Path ?? "$"}" });
    }

    /// <summary>Log events of AI generation (4000 range; change add-log-export, design D5 and D7).</summary>
    private static partial class Log
    {
        /// <summary>Debug: <c>GenerationCompleted</c> of the generation service carries the same at Information.</summary>
        [LoggerMessage(EventId = 4009, Level = LogLevel.Debug,
            Message = "OpenRouter generated {Count} proposals from {SourceLength} characters of source text")]
        public static partial void ProposalsGenerated(ILogger logger, int count, int sourceLength);

        /// <summary>
        /// The streamed answer could not be read as flashcards: only where reading stopped, never the answer (change
        /// refresh-generate-page-with-live-progress, design D8).
        /// </summary>
        [LoggerMessage(EventId = 4030, Level = LogLevel.Error,
            Message = "The streamed answer does not match the schema {SchemaName} at {JsonPath} (line {LineNumber}, byte {BytePosition})")]
        public static partial void StreamedAnswerUnreadable(ILogger logger, string schemaName, string? jsonPath,
            long? lineNumber, long? bytePosition);
    }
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
