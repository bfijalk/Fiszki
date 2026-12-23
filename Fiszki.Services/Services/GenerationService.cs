using Fiszki.Services.Commands;
using Fiszki.Services.Interfaces;
using Fiszki.Services.Models.AiGeneration;
using Fiszki.Services.Models.Generation;
using Fiszki.Services.Exceptions;
using Fiszki.Services.Exceptions.OpenRouter;
using Fiszki.Services.Mapping;
using Fiszki.Database;
using FluentValidation;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using System.Diagnostics;

namespace Fiszki.Services.Services;

public partial class GenerationService : IGenerationService
{
    /// <summary>The error shown when OpenRouter limited the requests (spec "Failed generation shows an error").</summary>
    public const string RateLimitedMessage = "Too many requests to the AI service. Please try again in a moment.";

    /// <summary>The error shown for any other failed generation (spec "Failed generation shows an error").</summary>
    public const string FailedMessage = "AI generation failed. Please try again.";

    private readonly ILogger<GenerationService> _logger;
    private readonly IValidator<StartGenerationCommand> _startValidator;
    private readonly IValidator<SaveProposalsCommand> _saveValidator;
    private readonly FiszkiDbContext _dbContext;
    private readonly IAiGenerationAvailability _availability;
    private readonly IFlashcardProposalGenerator _generator;
    private readonly ConcurrentDictionary<Guid, GenerationJob> _jobs = new();

    public GenerationService(
        ILogger<GenerationService> logger,
        IValidator<StartGenerationCommand> startValidator,
        IValidator<SaveProposalsCommand> saveValidator,
        FiszkiDbContext dbContext,
        IAiGenerationAvailability availability,
        IFlashcardProposalGenerator generator)
    {
        _logger = logger;
        _startValidator = startValidator;
        _saveValidator = saveValidator;
        _dbContext = dbContext;
        _availability = availability;
        _generator = generator;
    }

    public async Task<GenerationJobDto> StartAsync(StartGenerationCommand command, CancellationToken ct = default)
    {
        var vr = await _startValidator.ValidateAsync(new ValidationContext<StartGenerationCommand>(command), ct);
        if (!vr.IsValid)
        {
            Log.GenerationRefused(_logger, command.UserId, GenerationRefusal.InvalidInput, null);
            throw new ValidationException("Validation failed", vr.Errors);
        }

        // The key and its state are settled before the work starts (design D3): without an available key no
        // generation runs, so no caller can obtain proposals without a working key.
        var availability = await _availability.GetAsync(command.UserId, ct);
        if (!availability.CanGenerate)
        {
            Log.GenerationRefused(_logger, command.UserId, GenerationRefusal.Unavailable, availability.State);
            throw new AiGenerationUnavailableException(availability);
        }

        var resolvedKey = await _availability.ResolveKeyAsync(command.UserId, ct);
        var apiKey = resolvedKey.Key;

        var job = new GenerationJob
        {
            Id = Guid.NewGuid(),
            QueuedAt = DateTime.UtcNow,
            Status = GenerationStatusEnum.Queued,
            Command = command
        };

        _jobs.TryAdd(job.Id, job);

        // The length of the source text, never the text: it is user content (change add-log-export, design D7).
        Log.GenerationQueued(_logger, job.Id, command.UserId, command.SourceText.Length, command.MaxCards,
            resolvedKey.Source);

        _ = Task.Run(async () =>
        {
            var elapsed = Stopwatch.StartNew();
            try
            {
                // Only a queued job starts generating: a cancel that came first must not be overwritten (found while
                // adding the cancel log, change add-application-logging).
                if (job.Status == GenerationStatusEnum.Queued)
                {
                    job.Status = GenerationStatusEnum.Generating;
                }
                var proposals = await _generator.GenerateAsync(command, apiKey, ct);

                // Logged before the status changes, so whoever sees the job completed also finds its log.
                Log.GenerationCompleted(_logger, job.Id, command.UserId, proposals.Count, elapsed.ElapsedMilliseconds);
                job.Proposals = proposals;
                job.Status = GenerationStatusEnum.Completed;
            }
            // Refusals OpenRouter answers on purpose are expected: a Warning without a stack trace (design D7).
            catch (OpenRouterAuthException)
            {
                Refused(job, GenerationFailureKind.KeyRejected, FailedMessage, apiKey, AiCallRefusal.Unauthorized);
            }
            catch (OpenRouterInsufficientCreditsException)
            {
                Refused(job, GenerationFailureKind.NoCredits, FailedMessage, apiKey, AiCallRefusal.PaymentRequired);
            }
            catch (OpenRouterForbiddenException)
            {
                Refused(job, GenerationFailureKind.Other, FailedMessage, apiKey, AiCallRefusal.Forbidden);
            }
            catch (OpenRouterRateLimitException)
            {
                Refused(job, GenerationFailureKind.RateLimited, RateLimitedMessage);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                Log.GenerationCancelled(_logger, job.Id, command.UserId);
                Fail(job, GenerationFailureKind.Other, FailedMessage);
            }
            catch (Exception ex)
            {
                Log.GenerationFailedUnexpectedly(_logger, ex, job.Id, command.UserId, GenerationFailureKind.Other);
                Fail(job, GenerationFailureKind.Other, FailedMessage);
            }
        });

        return new GenerationJobDto(job.Id, job.QueuedAt, job.Status);
    }

    /// <summary>An expected refusal from OpenRouter: logged as a Warning, then the job fails as any other.</summary>
    private void Refused(GenerationJob job, GenerationFailureKind kind, string message,
        string? apiKey = null, AiCallRefusal? refusal = null)
    {
        Log.GenerationFailed(_logger, job.Id, job.Command.UserId, kind);
        Fail(job, kind, message, apiKey, refusal);
    }

    /// <summary>
    /// Marks the job failed without any proposals (no sample cards, design D5) and, for a refusal that says something
    /// about the key, tells the key states (design D4). The caller has logged the failure.
    /// </summary>
    private void Fail(GenerationJob job, GenerationFailureKind kind, string message,
        string? apiKey = null, AiCallRefusal? refusal = null)
    {
        if (apiKey is not null && refusal is { } r)
        {
            _availability.Report(apiKey, r);
        }

        job.Proposals = null;
        job.FailureKind = kind;
        job.Error = message;
        job.Status = GenerationStatusEnum.Failed;
    }

    public Task<GenerationStatusDto> GetStatusAsync(Guid jobId, CancellationToken ct = default)
    {
        if (!_jobs.TryGetValue(jobId, out var job))
        {
            throw new GenerationException($"Generation job {jobId} not found", GenerationStatusEnum.Failed);
        }

        return Task.FromResult(new GenerationStatusDto(
            job.Id,
            job.Status,
            job.Proposals?.Count ?? 0,
            job.Proposals,
            job.Error,
            job.FailureKind
        ));
    }

    public Task CancelAsync(Guid jobId, CancellationToken ct = default)
    {
        if (_jobs.TryGetValue(jobId, out var job))
        {
            job.Status = GenerationStatusEnum.Canceled;
            Log.GenerationCancelled(_logger, job.Id, job.Command.UserId);
        }

        return Task.CompletedTask;
    }

    public async Task<IReadOnlyList<Guid>> SaveProposalsAsync(Guid userId, SaveProposalsCommand command, CancellationToken ct = default)
    {
        var vr = await _saveValidator.ValidateAsync(new ValidationContext<SaveProposalsCommand>(command), ct);
        if (!vr.IsValid)
        {
            Log.ProposalsSaveRefused(_logger, userId, ProposalsSaveRefusal.InvalidInput);
            throw new ValidationException("Validation failed", vr.Errors);
        }

        var flashcards = command.Proposals
            .Where(p => p.IsAccepted && !p.IsRejected)
            .Select(p => FlashcardMapper.ToEntity(p, userId))
            .ToList();

        if (flashcards.Count == 0)
        {
            return Array.Empty<Guid>();
        }

        _dbContext.Flashcards.AddRange(flashcards);
        await _dbContext.SaveChangesAsync(ct);
        Log.ProposalsSaved(_logger, userId, flashcards.Count);

        return flashcards.Select(f => f.Id).ToList();
    }

    private class GenerationJob
    {
        public required Guid Id { get; init; }
        public required DateTime QueuedAt { get; init; }
        public GenerationStatusEnum Status { get; set; }
        public required StartGenerationCommand Command { get; init; }
        public IReadOnlyList<FlashcardProposalDto>? Proposals { get; set; }
        public string? Error { get; set; }
        public GenerationFailureKind? FailureKind { get; set; }
    }

    /// <summary>
    /// Log events of AI generation (4000 range; change add-log-export, design D5 and D7; the catalog of change
    /// add-application-logging, design D7). Never the source text or the proposals: they are user content.
    /// </summary>
    private static partial class Log
    {
        [LoggerMessage(EventId = 4001, Level = LogLevel.Warning,
            Message = "Generation for user {UserId} refused: {Reason} (AI availability {AvailabilityState})")]
        public static partial void GenerationRefused(ILogger logger, Guid userId, GenerationRefusal reason,
            AiKeyState? availabilityState);

        [LoggerMessage(EventId = 4002, Level = LogLevel.Information,
            Message = "Generation {JobId} queued for user {UserId}: {SourceLength} characters of source text, up to {MaxCards} cards, {KeySource} key")]
        public static partial void GenerationQueued(ILogger logger, Guid jobId, Guid userId, int sourceLength,
            int maxCards, AiKeySource keySource);

        [LoggerMessage(EventId = 4003, Level = LogLevel.Information,
            Message = "Generation {JobId} for user {UserId} completed with {ProposalCount} proposals in {ElapsedMs} ms")]
        public static partial void GenerationCompleted(ILogger logger, Guid jobId, Guid userId, int proposalCount,
            long elapsedMs);

        [LoggerMessage(EventId = 4004, Level = LogLevel.Warning,
            Message = "Generation {JobId} for user {UserId} was refused by OpenRouter: {FailureKind}")]
        public static partial void GenerationFailed(ILogger logger, Guid jobId, Guid userId,
            GenerationFailureKind failureKind);

        [LoggerMessage(EventId = 4005, Level = LogLevel.Error,
            Message = "Generation {JobId} for user {UserId} failed unexpectedly: {FailureKind}")]
        public static partial void GenerationFailedUnexpectedly(ILogger logger, Exception exception, Guid jobId,
            Guid userId, GenerationFailureKind failureKind);

        [LoggerMessage(EventId = 4006, Level = LogLevel.Information,
            Message = "Generation {JobId} for user {UserId} was cancelled")]
        public static partial void GenerationCancelled(ILogger logger, Guid jobId, Guid userId);

        [LoggerMessage(EventId = 4007, Level = LogLevel.Information, Message = "User {UserId} saved {Count} generated flashcards")]
        public static partial void ProposalsSaved(ILogger logger, Guid userId, int count);

        [LoggerMessage(EventId = 4008, Level = LogLevel.Warning, Message = "Saving proposals of user {UserId} refused: {Reason}")]
        public static partial void ProposalsSaveRefused(ILogger logger, Guid userId, ProposalsSaveRefusal reason);
    }

    /// <summary>Why a generation was refused; the names are part of the event (design D2).</summary>
    private enum GenerationRefusal { InvalidInput, Unavailable }

    /// <summary>Why saving proposals was refused; the names are part of the event (design D2).</summary>
    private enum ProposalsSaveRefusal { InvalidInput }
}
