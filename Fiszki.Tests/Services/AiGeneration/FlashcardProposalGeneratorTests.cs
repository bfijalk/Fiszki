using FluentAssertions;
using Fiszki.Services.Commands;
using Fiszki.Services.Exceptions.OpenRouter;
using Fiszki.Services.Interfaces.OpenRouter;
using Fiszki.Services.Models.OpenRouter;
using Fiszki.Services.Services.AiGeneration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Testing;
using Moq;
using Xunit;

namespace Fiszki.Tests.Services.AiGeneration;

/// <summary>Spec ai-generation-availability, "Fake AI model in test mode", "Failed generation shows an error"; design D6.</summary>
public class FlashcardProposalGeneratorTests
{
    private static StartGenerationCommand Command(int maxCards) => new()
    {
        UserId = Guid.NewGuid(),
        SourceText = new string('x', 60),
        Language = "en",
        MaxCards = maxCards
    };

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(50)]
    public async Task Fake_ReturnsTheRequestedNumberOfCompleteCards(int maxCards)
    {
        var proposals = await new FakeFlashcardProposalGenerator().GenerateAsync(Command(maxCards), apiKey: null);

        proposals.Should().HaveCount(maxCards);
        proposals.Should().OnlyContain(p => p.Front.Length > 0 && p.Back.Length > 0 && !string.IsNullOrEmpty(p.Example));
        proposals[0].Front.Should().Be("Test card 1");
        proposals.Select(p => p.Id).Should().OnlyHaveUniqueItems();
    }

    private readonly Mock<IOpenRouterChatService> _openRouter = new();

    private OpenRouterFlashcardProposalGenerator Real() => new(_openRouter.Object, NullLogger<OpenRouterFlashcardProposalGenerator>.Instance);

    private void SetUpSession() =>
        _openRouter.Setup(o => o.CreateSession(It.IsAny<string>(), It.IsAny<string>()))
            .Returns((string model, string key) => new ChatSession { Model = model, ApiKey = key });

    [Fact]
    public async Task OpenRouter_UsesTheResolvedKey_AndMapsTheCards()
    {
        SetUpSession();
        _openRouter.Setup(o => o.CompleteStructuredAsync<FlashcardGenerationResponse>(
                It.IsAny<ChatSession>(), It.IsAny<JsonSchemaDescriptor>(), It.IsAny<ChatCompletionOptions?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StructuredResult<FlashcardGenerationResponse>
            {
                Data = new FlashcardGenerationResponse
                {
                    Flashcards = new[] { new GeneratedFlashcard { Front = "kot", Back = "cat", Example = "Mam kota." } }
                },
                RawJson = "{}",
                BaseResult = new ChatCompletionResult { Content = "{}", Model = "m", RequestId = "r", Usage = new TokenUsage() }
            });

        var proposals = await Real().GenerateAsync(Command(5), "sk-or-v1-user-key");

        _openRouter.Verify(o => o.CreateSession(OpenRouterFlashcardProposalGenerator.Model, "sk-or-v1-user-key"));
        proposals.Should().ContainSingle().Which.Should().Match<Fiszki.Services.Models.Generation.FlashcardProposalDto>(
            p => p.Front == "kot" && p.Back == "cat" && p.Example == "Mam kota.");
    }

    [Fact]
    public async Task OpenRouter_LogsTheCountAndSourceLength_NeverTheSourceText()
    {
        // Spec observability, "No credentials or user content in logs" (change add-log-export, design D7).
        SetUpSession();
        _openRouter.Setup(o => o.CompleteStructuredAsync<FlashcardGenerationResponse>(
                It.IsAny<ChatSession>(), It.IsAny<JsonSchemaDescriptor>(), It.IsAny<ChatCompletionOptions?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StructuredResult<FlashcardGenerationResponse>
            {
                Data = new FlashcardGenerationResponse
                {
                    Flashcards = new[] { new GeneratedFlashcard { Front = "kot", Back = "cat", Example = "Mam kota." } }
                },
                RawJson = "{}",
                BaseResult = new ChatCompletionResult { Content = "{}", Model = "m", RequestId = "r", Usage = new TokenUsage() }
            });
        var logger = new FakeLogger<OpenRouterFlashcardProposalGenerator>();
        var sourceText = "zrodlo-3c55e0 " + new string('x', 60);

        await new OpenRouterFlashcardProposalGenerator(_openRouter.Object, logger)
            .GenerateAsync(Command(5) with { SourceText = sourceText }, "sk-or-v1-user-key");

        var record = logger.Collector.GetSnapshot().Should().ContainSingle().Subject;
        record.Id.Name.Should().Be("ProposalsGenerated");
        record.Level.Should().Be(LogLevel.Debug);
        record.GetStructuredStateValue("SourceLength").Should().Be(sourceText.Length.ToString());
        record.Message.Should().NotContain("zrodlo-3c55e0").And.NotContain("kot");
    }

    [Fact]
    public async Task OpenRouter_Failure_IsThrown_NotReplacedBySampleCards()
    {
        SetUpSession();
        _openRouter.Setup(o => o.CompleteStructuredAsync<FlashcardGenerationResponse>(
                It.IsAny<ChatSession>(), It.IsAny<JsonSchemaDescriptor>(), It.IsAny<ChatCompletionOptions?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OpenRouterTransientException("Server error"));

        var generate = () => Real().GenerateAsync(Command(5), "sk-or-v1-user-key");

        await generate.Should().ThrowAsync<OpenRouterTransientException>();
    }

    [Fact]
    public async Task OpenRouter_WithoutAKey_IsRefused()
    {
        var generate = () => Real().GenerateAsync(Command(5), apiKey: null);

        await generate.Should().ThrowAsync<ArgumentException>();
    }
}
