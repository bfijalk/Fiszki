using AutoFixture.Xunit2;
using FluentAssertions;
using FluentValidation;
using FluentValidation.Results;
using Fiszki.Services.Commands;
using Fiszki.Services.Exceptions;
using Fiszki.Services.Exceptions.OpenRouter;
using Fiszki.Services.Interfaces;
using Fiszki.Services.Models.AiGeneration;
using Fiszki.Services.Models.Generation;
using Fiszki.Services.Services;
using Fiszki.Tests.Helpers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Moq;
using Xunit;

namespace Fiszki.Tests.Services;

/// <summary>
/// Generation jobs and saving proposals. Spec ai-generation-availability, "Generation is not started without an
/// available key", "Failed generation shows an error", "Generation results update the key state"; design D3, D5.
/// </summary>
public class GenerationServiceTests : IDisposable
{
    private const string Key = "sk-or-v1-resolved-key";

    private readonly Mock<IValidator<StartGenerationCommand>> _startValidatorMock = new();
    private readonly Mock<IValidator<SaveProposalsCommand>> _saveValidatorMock = new();
    private readonly Mock<IAiGenerationAvailability> _availability = new();
    private readonly Mock<IFlashcardProposalGenerator> _generator = new();
    private readonly FakeLogger<GenerationService> _logger = new();
    private readonly GenerationService _generationService;
    private readonly Database.FiszkiDbContext _dbContext;

    public GenerationServiceTests()
    {
        _dbContext = TestDbContextFactory.CreateInMemoryContext();
        _generationService = new GenerationService(
            _logger,
            _startValidatorMock.Object,
            _saveValidatorMock.Object,
            _dbContext,
            _availability.Object,
            _generator.Object);

        _startValidatorMock
            .Setup(v => v.ValidateAsync(It.IsAny<IValidationContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ValidationResult());
        KeyIs(AiKeyState.Available);
        _generator
            .Setup(g => g.GenerateAsync(It.IsAny<StartGenerationCommand>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { new FlashcardProposalDto(Guid.NewGuid(), "kot", "cat", "Mam kota.", null) });
    }

    public void Dispose() => _dbContext.Dispose();

    private void KeyIs(AiKeyState state, AiKeySource source = AiKeySource.Application)
    {
        _availability.Setup(a => a.GetAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AiAvailability(state, source));
        _availability.Setup(a => a.ResolveKeyAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResolvedAiKey(state == AiKeyState.NotConfigured ? null : Key, source, false));
    }

    private void GeneratorThrows(Exception ex) =>
        _generator
            .Setup(g => g.GenerateAsync(It.IsAny<StartGenerationCommand>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(ex);

    private static StartGenerationCommand Command(Guid? userId = null) => new()
    {
        UserId = userId ?? Guid.NewGuid(),
        SourceText = "test text about cats and dogs, long enough for the validator",
        Language = "en",
        MaxCards = 5
    };

    private async Task<GenerationStatusDto> RunToEndAsync(StartGenerationCommand command)
    {
        var job = await _generationService.StartAsync(command);
        for (var i = 0; i < 200; i++)
        {
            var status = await _generationService.GetStatusAsync(job.JobId);
            if (status.Status is GenerationStatusEnum.Completed or GenerationStatusEnum.Failed)
            {
                return status;
            }

            await Task.Delay(10);
        }

        throw new TimeoutException("The generation job did not finish.");
    }

    [Fact]
    public async Task StartAsync_WithValidCommand_ReturnsAQueuedJob()
    {
        var result = await _generationService.StartAsync(Command());

        result.JobId.Should().NotBeEmpty();
        result.Status.Should().Be(GenerationStatusEnum.Queued);
        result.QueuedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task StartAsync_WithInvalidCommand_ThrowsValidationException()
    {
        _startValidatorMock
            .Setup(v => v.ValidateAsync(It.IsAny<ValidationContext<StartGenerationCommand>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ValidationResult(new[] { new ValidationFailure("SourceText", "Validation failed") }));

        var act = () => _generationService.StartAsync(Command());

        await act.Should().ThrowAsync<ValidationException>().Where(e => e.Message.Contains("Validation failed"));
    }

    [Fact]
    public async Task Generation_UsesTheKeyResolvedForTheUser()
    {
        var userId = Guid.NewGuid();

        var status = await RunToEndAsync(Command(userId));

        status.Status.Should().Be(GenerationStatusEnum.Completed);
        status.Proposals.Should().ContainSingle().Which.Front.Should().Be("kot");
        _availability.Verify(a => a.ResolveKeyAsync(userId, It.IsAny<CancellationToken>()));
        _generator.Verify(g => g.GenerateAsync(It.Is<StartGenerationCommand>(c => c.UserId == userId), Key, It.IsAny<CancellationToken>()));
    }

    [Theory]
    [InlineData(AiKeyState.NotConfigured)]
    [InlineData(AiKeyState.Rejected)]
    [InlineData(AiKeyState.NoCredits)]
    public async Task StartAsync_WithoutAnAvailableKey_IsRefused_AndNothingRuns(AiKeyState state)
    {
        KeyIs(state, AiKeySource.User);

        var act = () => _generationService.StartAsync(Command());

        (await act.Should().ThrowAsync<AiGenerationUnavailableException>())
            .Which.Availability.Should().Be(new AiAvailability(state, AiKeySource.User));
        _generator.Verify(g => g.GenerateAsync(It.IsAny<StartGenerationCommand>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task StartAsync_WhenTheKeyCouldNotBeChecked_StillRuns()
    {
        KeyIs(AiKeyState.Unknown);

        var status = await RunToEndAsync(Command());

        status.Status.Should().Be(GenerationStatusEnum.Completed);
    }

    public static TheoryData<Exception, GenerationFailureKind, string> Failures => new()
    {
        { new OpenRouterAuthException("Authentication failed"), GenerationFailureKind.KeyRejected, GenerationService.FailedMessage },
        { new OpenRouterInsufficientCreditsException("Insufficient credits"), GenerationFailureKind.NoCredits, GenerationService.FailedMessage },
        { new OpenRouterRateLimitException("Rate limit exceeded"), GenerationFailureKind.RateLimited, GenerationService.RateLimitedMessage },
        { new OpenRouterForbiddenException("Forbidden"), GenerationFailureKind.Other, GenerationService.FailedMessage },
        { new OpenRouterTransientException("Server error"), GenerationFailureKind.Other, GenerationService.FailedMessage },
        { new OpenRouterSchemaValidationException("Unreadable", new[] { "bad" }), GenerationFailureKind.Other, GenerationService.FailedMessage },
        { new HttpRequestException("API unavailable"), GenerationFailureKind.Other, GenerationService.FailedMessage },
    };

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task FailedGeneration_FailsTheJobWithItsKind_AndNoProposals(Exception failure, GenerationFailureKind kind, string message)
    {
        GeneratorThrows(failure);

        var status = await RunToEndAsync(Command());

        status.Status.Should().Be(GenerationStatusEnum.Failed);
        status.FailureKind.Should().Be(kind);
        status.Error.Should().Be(message);
        status.Proposals.Should().BeNull("no placeholder or sample cards are made");
        status.ProposalsGenerated.Should().Be(0);
    }

    // Spec observability, "No credentials or user content in logs", scenario "Flashcard generation" (change
    // add-log-export, design D7).

    private const string DistinctiveSourceText = "zrodlo-7f3a91 a source text no log may ever contain, long enough";

    [Fact]
    public async Task CompletedGeneration_IsLoggedWithTheSourceLength_NeverTheSourceText()
    {
        var command = Command() with { SourceText = DistinctiveSourceText };

        var status = await RunToEndAsync(command);

        status.Status.Should().Be(GenerationStatusEnum.Completed);
        var records = _logger.Collector.GetSnapshot();
        var queued = records.Single(r => r.Id.Name == "GenerationQueued");
        queued.Level.Should().Be(LogLevel.Information);
        queued.GetStructuredStateValue("SourceLength").Should().Be(DistinctiveSourceText.Length.ToString());
        queued.GetStructuredStateValue("UserId").Should().Be(command.UserId.ToString());
        var completed = records.Single(r => r.Id.Name == "GenerationCompleted");
        completed.GetStructuredStateValue("ProposalCount").Should().Be("1");
        records.Should().NotContain(r => r.Message.Contains("zrodlo-7f3a91")
                                         || r.StructuredState!.Any(kv => (kv.Value ?? "").Contains("zrodlo-7f3a91")),
            "the source text is user content");
    }

    public static TheoryData<Exception, LogLevel, bool> FailureLevels => new()
    {
        { new OpenRouterAuthException("Authentication failed"), LogLevel.Warning, false },
        { new OpenRouterInsufficientCreditsException("Insufficient credits"), LogLevel.Warning, false },
        { new OpenRouterRateLimitException("Rate limit exceeded"), LogLevel.Warning, false },
        { new OpenRouterForbiddenException("Forbidden"), LogLevel.Warning, false },
        { new OpenRouterTransientException("Server error"), LogLevel.Error, true },
        { new HttpRequestException("API unavailable"), LogLevel.Error, true },
    };

    [Theory]
    [MemberData(nameof(FailureLevels))]
    public async Task FailedGeneration_IsAWarningWhenOpenRouterRefused_AndAnErrorWithTheExceptionOtherwise(
        Exception failure, LogLevel level, bool withException)
    {
        GeneratorThrows(failure);

        await RunToEndAsync(Command() with { SourceText = DistinctiveSourceText });

        var failed = _logger.Collector.GetSnapshot().Single(r => r.Level >= LogLevel.Warning);
        failed.Level.Should().Be(level);
        failed.Id.Name.Should().Be(withException ? "GenerationFailedUnexpectedly" : "GenerationFailed");
        (failed.Exception is not null).Should().Be(withException, "an expected refusal is logged without a stack trace");
        failed.Message.Should().NotContain("zrodlo-7f3a91");
    }

    // Spec observability, "AI generation is logged" and "Routine reads are not logged above Debug" (change
    // add-application-logging, task 4.1).

    [Fact]
    public async Task AGenerationRefusedForAnUnavailableKey_IsAWarningWithTheState()
    {
        KeyIs(AiKeyState.Rejected, AiKeySource.User);
        var command = Command();

        var act = () => _generationService.StartAsync(command);
        await act.Should().ThrowAsync<AiGenerationUnavailableException>();

        var refused = _logger.Collector.GetSnapshot().Should().ContainSingle(r => r.Id.Name == "GenerationRefused").Subject;
        refused.Level.Should().Be(LogLevel.Warning);
        refused.GetStructuredStateValue("Reason").Should().Be("Unavailable");
        refused.GetStructuredStateValue("AvailabilityState").Should().Be(nameof(AiKeyState.Rejected));
        refused.GetStructuredStateValue("UserId").Should().Be(command.UserId.ToString());
    }

    [Fact]
    public async Task AQueuedGeneration_CarriesItsKeySource_AndPollingItsStatus_LogsNothingAboveDebug()
    {
        KeyIs(AiKeyState.Available, AiKeySource.User);

        var job = await _generationService.StartAsync(Command());
        var polls = 0;
        while ((await _generationService.GetStatusAsync(job.JobId)).Status is not (GenerationStatusEnum.Completed or GenerationStatusEnum.Failed))
        {
            polls++;
            await Task.Delay(10);
        }
        await _generationService.GetStatusAsync(job.JobId);

        var records = _logger.Collector.GetSnapshot();
        records.Single(r => r.Id.Name == "GenerationQueued").GetStructuredStateValue("KeySource").Should().Be("User");
        records.Where(r => r.Level >= LogLevel.Information).Select(r => r.Id.Name)
            .Should().Equal(new[] { "GenerationQueued", "GenerationCompleted" }, "status checks are reads ({0} polls)", polls);
    }

    [Fact]
    public async Task CancellingAndSavingProposals_AreLogged()
    {
        var never = new TaskCompletionSource<IReadOnlyList<FlashcardProposalDto>>();
        _generator
            .Setup(g => g.GenerateAsync(It.IsAny<StartGenerationCommand>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(never.Task);
        var userId = Guid.NewGuid();
        var job = await _generationService.StartAsync(Command(userId));
        await _generationService.CancelAsync(job.JobId);
        _saveValidatorMock
            .Setup(v => v.ValidateAsync(It.IsAny<IValidationContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ValidationResult());
        await _generationService.SaveProposalsAsync(userId, new SaveProposalsCommand
        {
            Proposals = new List<FlashcardProposalDto>
            {
                new(Guid.NewGuid(), "front-secret-1", "back-secret-1", "ex", null, true, false),
                new(Guid.NewGuid(), "front-secret-2", "back-secret-2", "ex", null, true, false),
            }
        });

        var records = _logger.Collector.GetSnapshot();
        records.Single(r => r.Id.Name == "GenerationCancelled").GetStructuredStateValue("JobId").Should().Be(job.JobId.ToString());
        var saved = records.Single(r => r.Id.Name == "ProposalsSaved");
        saved.GetStructuredStateValue("Count").Should().Be("2");
        saved.GetStructuredStateValue("UserId").Should().Be(userId.ToString());
        records.Should().NotContain(r => r.Message.Contains("secret"));
    }

    [Fact]
    public void Messages_AreTheOnesOfTheSpec()
    {
        GenerationService.FailedMessage.Should().Be("AI generation failed. Please try again.");
        GenerationService.RateLimitedMessage.Should().Be("Too many requests to the AI service. Please try again in a moment.");
    }

    public static TheoryData<Exception, AiCallRefusal> KeyRefusals => new()
    {
        { new OpenRouterAuthException("refused"), AiCallRefusal.Unauthorized },
        { new OpenRouterInsufficientCreditsException("refused"), AiCallRefusal.PaymentRequired },
        { new OpenRouterForbiddenException("refused"), AiCallRefusal.Forbidden },
    };

    [Theory]
    [MemberData(nameof(KeyRefusals))]
    public async Task RefusalsAboutTheKey_AreReportedToTheKeyStates(Exception failure, AiCallRefusal refusal)
    {
        GeneratorThrows(failure);

        await RunToEndAsync(Command());

        _availability.Verify(a => a.Report(Key, refusal), Times.Once);
    }

    [Fact]
    public async Task OtherFailures_AreNotReportedToTheKeyStates()
    {
        GeneratorThrows(new OpenRouterRateLimitException("Rate limit exceeded"));

        await RunToEndAsync(Command());

        _availability.Verify(a => a.Report(It.IsAny<string>(), It.IsAny<AiCallRefusal>()), Times.Never);
    }

    [Fact]
    public async Task GetStatusAsync_WithExistingJob_ReturnsItsStatus()
    {
        var job = await _generationService.StartAsync(Command());

        var result = await _generationService.GetStatusAsync(job.JobId);

        result.JobId.Should().Be(job.JobId);
        result.Status.Should().BeOneOf(GenerationStatusEnum.Queued, GenerationStatusEnum.Generating, GenerationStatusEnum.Completed);
    }

    [Fact]
    public async Task GetStatusAsync_WithNonExistentJob_ThrowsGenerationException()
    {
        var nonExistentJobId = Guid.NewGuid();

        var act = () => _generationService.GetStatusAsync(nonExistentJobId);

        await act.Should().ThrowAsync<GenerationException>().WithMessage($"Generation job {nonExistentJobId} not found");
    }

    [Fact]
    public async Task CancelAsync_WithExistingJob_CancelsTheJob()
    {
        var never = new TaskCompletionSource<IReadOnlyList<FlashcardProposalDto>>();
        _generator
            .Setup(g => g.GenerateAsync(It.IsAny<StartGenerationCommand>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Returns(never.Task);
        var job = await _generationService.StartAsync(Command());

        await _generationService.CancelAsync(job.JobId);

        (await _generationService.GetStatusAsync(job.JobId)).Status.Should().Be(GenerationStatusEnum.Canceled);
    }

    [Fact]
    public async Task CancelAsync_WithNonExistentJob_IsIdempotent()
    {
        var act = () => _generationService.CancelAsync(Guid.NewGuid());

        await act.Should().NotThrowAsync();
    }

    [Theory]
    [AutoData]
    public async Task SaveProposalsAsync_WithValidCommand_ShouldSaveAcceptedProposals(Guid userId)
    {
        var proposals = new List<FlashcardProposalDto>
        {
            new(Guid.NewGuid(), "Front 1", "Back 1", "Example 1", null, true, false),
            new(Guid.NewGuid(), "Front 2", "Back 2", "Example 2", null, false, true),
            new(Guid.NewGuid(), "Front 3", "Back 3", "Example 3", null, true, false)
        };
        _saveValidatorMock
            .Setup(v => v.ValidateAsync(It.IsAny<IValidationContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ValidationResult());

        var result = await _generationService.SaveProposalsAsync(userId, new SaveProposalsCommand { Proposals = proposals });

        result.Should().HaveCount(2);
        var savedFlashcards = _dbContext.Flashcards.Where(f => f.UserId == userId).ToList();
        savedFlashcards.Should().HaveCount(2);
        savedFlashcards.Should().OnlyContain(f => f.CreationSource == Database.Entities.CreationSource.Ai);
    }

    [Theory]
    [AutoData]
    public async Task SaveProposalsAsync_WithNoAcceptedProposals_ShouldReturnEmptyList(Guid userId)
    {
        var proposals = new List<FlashcardProposalDto>
        {
            new(Guid.NewGuid(), "Front 1", "Back 1", "Example 1", null, false, true),
            new(Guid.NewGuid(), "Front 2", "Back 2", "Example 2", null, false, true)
        };
        _saveValidatorMock
            .Setup(v => v.ValidateAsync(It.IsAny<IValidationContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ValidationResult());

        var result = await _generationService.SaveProposalsAsync(userId, new SaveProposalsCommand { Proposals = proposals });

        result.Should().BeEmpty();
        _dbContext.Flashcards.Where(f => f.UserId == userId).Should().BeEmpty();
    }

    [Theory]
    [AutoData]
    public async Task SaveProposalsAsync_WithInvalidCommand_ShouldThrowValidationException(Guid userId)
    {
        _saveValidatorMock
            .Setup(v => v.ValidateAsync(It.IsAny<ValidationContext<SaveProposalsCommand>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ValidationResult(new[] { new ValidationFailure("Proposals", "Validation failed") }));

        var act = () => _generationService.SaveProposalsAsync(userId, new SaveProposalsCommand { Proposals = new List<FlashcardProposalDto>() });

        await act.Should().ThrowAsync<ValidationException>().Where(e => e.Message.Contains("Validation failed"));
    }
}
