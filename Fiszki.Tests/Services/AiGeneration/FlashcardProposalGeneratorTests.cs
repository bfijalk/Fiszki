using System.Diagnostics;
using FluentAssertions;
using Fiszki.Services.Commands;
using Fiszki.Services.Exceptions;
using Fiszki.Services.Exceptions.OpenRouter;
using Fiszki.Services.Interfaces.OpenRouter;
using Fiszki.Services.Models.Generation;
using Fiszki.Services.Models.OpenRouter;
using Fiszki.Services.Services.AiGeneration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace Fiszki.Tests.Services.AiGeneration;

/// <summary>
/// Spec ai-generation-availability, "Fake AI model in test mode", "Failed generation shows an error"; design D6 of
/// add-account-panel-and-ai-availability; the streamed generation of change refresh-generate-page-with-live-progress,
/// design D3.
/// </summary>
public class FlashcardProposalGeneratorTests
{
    private static StartGenerationCommand Command(int maxCards) => new()
    {
        UserId = Guid.NewGuid(),
        SourceText = new string('x', 60),
        Language = "en",
        MaxCards = maxCards
    };

    private static async Task<List<FlashcardProposalDto>> ReadAll(IAsyncEnumerable<FlashcardProposalDto> proposals,
        List<FlashcardProposalDto>? into = null)
    {
        var list = into ?? new List<FlashcardProposalDto>();
        await foreach (var proposal in proposals)
        {
            list.Add(proposal);
        }
        return list;
    }

    // The fake model (task 2.3)

    private static FakeFlashcardProposalGenerator Fake(TimeSpan delay) =>
        new(Options.Create(new OpenRouterOptions { FakeModelCardDelay = delay }));

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(50)]
    public async Task Fake_ReturnsTheRequestedNumberOfCompleteCards_InOrder(int maxCards)
    {
        var proposals = await ReadAll(Fake(TimeSpan.Zero).StreamAsync(Command(maxCards), apiKey: null));

        proposals.Should().HaveCount(maxCards);
        proposals.Should().OnlyContain(p => p.Front.Length > 0 && p.Back.Length > 0 && !string.IsNullOrEmpty(p.Example));
        proposals.Select(p => p.Front).Should().Equal(Enumerable.Range(1, maxCards).Select(n => $"Test card {n}"));
        proposals.Select(p => p.Id).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task Fake_PausesBeforeEachCard()
    {
        var arrivals = new List<long>();
        var clock = Stopwatch.StartNew();

        await foreach (var _ in Fake(TimeSpan.FromMilliseconds(60)).StreamAsync(Command(3), apiKey: null))
        {
            arrivals.Add(clock.ElapsedMilliseconds);
        }

        arrivals.Should().HaveCount(3);
        (arrivals[2] - arrivals[0]).Should().BeGreaterThanOrEqualTo(100, "two pauses of 60 ms lie between the first and the third card");
    }

    [Fact]
    public async Task Fake_StopsWhenCancelled()
    {
        using var cancel = new CancellationTokenSource();
        var proposals = new List<FlashcardProposalDto>();

        var read = async () =>
        {
            await foreach (var proposal in Fake(TimeSpan.FromMilliseconds(30)).StreamAsync(Command(20), null, cancel.Token))
            {
                proposals.Add(proposal);
                cancel.Cancel();
            }
        };

        await read.Should().ThrowAsync<OperationCanceledException>();
        proposals.Should().ContainSingle();
    }

    // The OpenRouter generator (task 2.2)

    private readonly Mock<IOpenRouterChatService> _openRouter = new();
    private ChatCompletionOptions? _sentOptions;

    private OpenRouterFlashcardProposalGenerator Real(ILogger<OpenRouterFlashcardProposalGenerator>? logger = null) =>
        new(_openRouter.Object, logger ?? NullLogger<OpenRouterFlashcardProposalGenerator>.Instance);

    private void Answers(Func<IAsyncEnumerable<ChatStreamChunk>> chunks)
    {
        _openRouter.Setup(o => o.CreateSession(It.IsAny<string>(), It.IsAny<string>()))
            .Returns((string model, string key) => new ChatSession { Model = model, ApiKey = key });
        _openRouter.Setup(o => o.CreateOptions(It.IsAny<Action<ChatCompletionOptionsBuilder>>()))
            .Returns((Action<ChatCompletionOptionsBuilder> build) =>
            {
                var builder = new ChatCompletionOptionsBuilder();
                build(builder);
                return builder.Build();
            });
        _openRouter.Setup(o => o.StreamAsync(It.IsAny<ChatSession>(), It.IsAny<ChatCompletionOptions?>(), It.IsAny<CancellationToken>()))
            .Callback((ChatSession _, ChatCompletionOptions? options, CancellationToken _) => _sentOptions = options)
            .Returns(chunks);
    }

    private static ChatStreamChunk Text(string text) => new() { TextDelta = text };

    private static ChatStreamChunk End(string reason) => new() { FinishReason = reason, Usage = new TokenUsage() };

    private static async IAsyncEnumerable<ChatStreamChunk> Chunks(params ChatStreamChunk[] chunks)
    {
        foreach (var chunk in chunks)
        {
            await Task.Yield();
            yield return chunk;
        }
    }

    private const string Kot = """{"front":"kot","back":"cat","example":"Mam kota."}""";
    private const string Pies = """{"front":"pies","back":"dog","example":"Mam psa."}""";

    [Fact]
    public async Task OpenRouter_UsesTheResolvedKey_AndMapsTheCards()
    {
        Answers(() => Chunks(Text("{\"flashcards\":[" + Kot), Text("," + Pies + "]}"), End("stop")));

        var proposals = await ReadAll(Real().StreamAsync(Command(5), "sk-or-v1-user-key"));

        _openRouter.Verify(o => o.CreateSession(OpenRouterFlashcardProposalGenerator.Model, "sk-or-v1-user-key"));
        proposals.Select(p => (p.Front, p.Back, p.Example)).Should().Equal(("kot", "cat", "Mam kota."), ("pies", "dog", "Mam psa."));
        proposals.Should().OnlyContain(p => p.Notes == null && p.Id != Guid.Empty);
    }

    [Fact]
    public async Task OpenRouter_ReturnsACard_BeforeTheRestOfTheAnswerArrives()
    {
        var rest = new TaskCompletionSource();
        async IAsyncEnumerable<ChatStreamChunk> Waiting()
        {
            yield return Text("{\"flashcards\":[" + Kot);
            await rest.Task;
            yield return Text("]}");
            yield return End("stop");
        }
        Answers(Waiting);

        await using var proposals = Real().StreamAsync(Command(5), "sk-or-v1-user-key").GetAsyncEnumerator();

        (await proposals.MoveNextAsync()).Should().BeTrue();
        proposals.Current.Front.Should().Be("kot");
        rest.SetResult();
        (await proposals.MoveNextAsync()).Should().BeFalse();
    }

    [Theory]
    [InlineData(1, 320)]
    [InlineData(20, 2600)]
    [InlineData(50, 6200)]
    public async Task OpenRouter_SetsTheTokenLimit_FromTheNumberOfCards(int cards, int maxTokens)
    {
        Answers(() => Chunks(Text("{\"flashcards\":[" + Kot + "]}"), End("stop")));

        await ReadAll(Real().StreamAsync(Command(cards), "sk-or-v1-user-key"));

        _sentOptions!.MaxTokens.Should().Be(maxTokens);
        _sentOptions.StructuredSchema.Should().NotBeNull();
    }

    [Fact]
    public async Task OpenRouter_AnAnswerCutShort_ThrowsAfterTheCardsItCompleted()
    {
        Answers(() => Chunks(Text("{\"flashcards\":[" + Kot + ",{\"front\":\"pi"), End("length")));
        var proposals = new List<FlashcardProposalDto>();

        var read = () => ReadAll(Real().StreamAsync(Command(5), "sk-or-v1-user-key"), proposals);

        (await read.Should().ThrowAsync<AiAnswerCutShortException>()).Which.CardCount.Should().Be(1);
        proposals.Should().ContainSingle().Which.Front.Should().Be("kot");
    }

    [Fact]
    public async Task OpenRouter_AnAnswerThatEndsIncomplete_IsUnreadable_AndLoggedWithoutItsText()
    {
        var logger = new FakeLogger<OpenRouterFlashcardProposalGenerator>();
        Answers(() => Chunks(Text("{\"flashcards\":[" + Kot + ",{\"front\":\"pies-sekret"), End("stop")));

        var read = () => ReadAll(Real(logger).StreamAsync(Command(5), "sk-or-v1-user-key"));

        await read.Should().ThrowAsync<OpenRouterSchemaValidationException>();
        var unreadable = logger.Collector.GetSnapshot().Should().ContainSingle(r => r.Id.Name == "StreamedAnswerUnreadable").Subject;
        unreadable.Level.Should().Be(LogLevel.Error);
        logger.Collector.GetSnapshot().Should().NotContain(r => r.Message.Contains("kot") || r.Message.Contains("sekret"));
    }

    [Fact]
    public async Task OpenRouter_LogsTheCountAndSourceLength_NeverTheSourceText()
    {
        // Spec observability, "No credentials or user content in logs" (change add-log-export, design D7).
        Answers(() => Chunks(Text("{\"flashcards\":[" + Kot + "]}"), End("stop")));
        var logger = new FakeLogger<OpenRouterFlashcardProposalGenerator>();
        var sourceText = "zrodlo-3c55e0 " + new string('x', 60);

        await ReadAll(Real(logger).StreamAsync(Command(5) with { SourceText = sourceText }, "sk-or-v1-user-key"));

        var record = logger.Collector.GetSnapshot().Should().ContainSingle().Subject;
        record.Id.Name.Should().Be("ProposalsGenerated");
        record.Level.Should().Be(LogLevel.Debug);
        record.GetStructuredStateValue("Count").Should().Be("1");
        record.GetStructuredStateValue("SourceLength").Should().Be(sourceText.Length.ToString());
        record.Message.Should().NotContain("zrodlo-3c55e0").And.NotContain("kot");
    }

    [Fact]
    public async Task OpenRouter_Failure_IsThrown_NotReplacedBySampleCards()
    {
        async IAsyncEnumerable<ChatStreamChunk> Failing()
        {
            yield return Text("{\"flashcards\":[" + Kot);
            await Task.Yield();
            throw new OpenRouterTransientException("The streamed answer broke off");
        }
        Answers(Failing);
        var proposals = new List<FlashcardProposalDto>();

        var read = () => ReadAll(Real().StreamAsync(Command(5), "sk-or-v1-user-key"), proposals);

        await read.Should().ThrowAsync<OpenRouterTransientException>();
        proposals.Should().ContainSingle().Which.Front.Should().Be("kot", "only the real card that arrived, no sample cards");
    }

    [Fact]
    public async Task OpenRouter_WithoutAKey_IsRefused()
    {
        var read = () => ReadAll(Real().StreamAsync(Command(5), apiKey: null));

        await read.Should().ThrowAsync<ArgumentException>();
    }
}
