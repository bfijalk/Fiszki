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

namespace Fiszki.Services.Services;

public class GenerationService : IGenerationService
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
            throw new ValidationException("Validation failed", vr.Errors);
        }

        // The key and its state are settled before the work starts (design D3): without an available key no
        // generation runs, so no caller can obtain proposals without a working key.
        var availability = await _availability.GetAsync(command.UserId, ct);
        if (!availability.CanGenerate)
        {
            throw new AiGenerationUnavailableException(availability);
        }

        var apiKey = (await _availability.ResolveKeyAsync(command.UserId, ct)).Key;

        var job = new GenerationJob
        {
            Id = Guid.NewGuid(),
            QueuedAt = DateTime.UtcNow,
            Status = GenerationStatusEnum.Queued,
            Command = command
        };

        _jobs.TryAdd(job.Id, job);

        _ = Task.Run(async () =>
        {
            try
            {
                job.Status = GenerationStatusEnum.Generating;
                _logger.LogInformation("Starting flashcard generation for job {JobId} with topic: {Topic}",
                    job.Id, command.SourceText);

                job.Proposals = await _generator.GenerateAsync(command, apiKey, ct);
                job.Status = GenerationStatusEnum.Completed;

                _logger.LogInformation("Completed flashcard generation for job {JobId}. Generated {Count} proposals",
                    job.Id, job.Proposals.Count);
            }
            catch (OpenRouterAuthException ex)
            {
                Fail(job, GenerationFailureKind.KeyRejected, FailedMessage, ex, apiKey, AiCallRefusal.Unauthorized);
            }
            catch (OpenRouterInsufficientCreditsException ex)
            {
                Fail(job, GenerationFailureKind.NoCredits, FailedMessage, ex, apiKey, AiCallRefusal.PaymentRequired);
            }
            catch (OpenRouterForbiddenException ex)
            {
                Fail(job, GenerationFailureKind.Other, FailedMessage, ex, apiKey, AiCallRefusal.Forbidden);
            }
            catch (OpenRouterRateLimitException ex)
            {
                Fail(job, GenerationFailureKind.RateLimited, RateLimitedMessage, ex);
            }
            catch (Exception ex)
            {
                Fail(job, GenerationFailureKind.Other, FailedMessage, ex);
            }
        });

        return new GenerationJobDto(job.Id, job.QueuedAt, job.Status);
    }

    /// <summary>
    /// Marks the job failed without any proposals (no sample cards, design D5) and, for a refusal that says something
    /// about the key, tells the key states (design D4).
    /// </summary>
    private void Fail(GenerationJob job, GenerationFailureKind kind, string message, Exception ex,
        string? apiKey = null, AiCallRefusal? refusal = null)
    {
        _logger.LogError(ex, "Flashcard generation failed for job {JobId} ({FailureKind})", job.Id, kind);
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
        }

        return Task.CompletedTask;
    }

    public async Task<IReadOnlyList<Guid>> SaveProposalsAsync(Guid userId, SaveProposalsCommand command, CancellationToken ct = default)
    {
        var vr = await _saveValidator.ValidateAsync(new ValidationContext<SaveProposalsCommand>(command), ct);
        if (!vr.IsValid)
        {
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
}
