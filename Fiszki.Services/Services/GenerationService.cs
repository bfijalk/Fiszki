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
using System.Collections.Immutable;
using System.Diagnostics;

namespace Fiszki.Services.Services;

/// <summary>
/// Runs AI generation jobs in memory for one circuit. Each job streams its proposals as they arrive, owns its
/// cancellation and ends in a final state that nothing overwrites (change refresh-generate-page-with-live-progress,
/// design D4).
/// </summary>
public partial class GenerationService : IGenerationService, IDisposable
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

        var job = new GenerationJob(Guid.NewGuid(), DateTime.UtcNow, command);
        _jobs.TryAdd(job.Id, job);

        // The length of the source text, never the text: it is user content (change add-log-export, design D7).
        Log.GenerationQueued(_logger, job.Id, command.UserId, command.SourceText.Length, command.MaxCards,
            resolvedKey.Source);

        // The work runs on the job's own token, never the caller's: only Cancel or the end of the circuit stops it.
        _ = Task.Run(() => RunAsync(job, apiKey));

        return new GenerationJobDto(job.Id, job.QueuedAt, GenerationStatusEnum.Queued);
    }

    private async Task RunAsync(GenerationJob job, string? apiKey)
    {
        var ct = job.Cancellation.Token;
        var userId = job.Command.UserId;
        try
        {
            // Only a queued job starts generating: a cancel that came first is final.
            if (!job.TryStart())
            {
                return;
            }

            await foreach (var proposal in _generator.StreamAsync(job.Command, apiKey, ct))
            {
                if (!job.TryAdd(proposal))
                {
                    // The job ended meanwhile (a cancel): leaving the loop closes the AI's answer.
                    return;
                }
            }

            // Logged as the state changes, so whoever sees the job completed also finds its log.
            job.TryFinish(GenerationStatusEnum.Completed, null, null,
                count => Log.GenerationCompleted(_logger, job.Id, userId, count, job.ElapsedMs));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Cancel made the job final and logged it; this only ends the work.
            CancelJob(job);
        }
        // Refusals OpenRouter answers on purpose, and an answer cut short by its token limit, are expected: a Warning
        // without a stack trace (design D7 of add-log-export; change refresh-generate-page-with-live-progress, D8).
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
        catch (AiAnswerCutShortException)
        {
            Refused(job, GenerationFailureKind.AnswerCutShort, FailedMessage);
        }
        catch (Exception ex)
        {
            Fail(job, GenerationFailureKind.Other, FailedMessage,
                count => Log.GenerationFailedUnexpectedly(_logger, ex, job.Id, userId, GenerationFailureKind.Other, count));
        }
    }

    /// <summary>An expected refusal: logged as a Warning, then the job fails as any other.</summary>
    private void Refused(GenerationJob job, GenerationFailureKind kind, string message,
        string? apiKey = null, AiCallRefusal? refusal = null) =>
        Fail(job, kind, message, count => Log.GenerationFailed(_logger, job.Id, job.Command.UserId, kind, count),
            apiKey, refusal);

    /// <summary>
    /// Marks the job failed, keeping the proposals that arrived before the failure and adding none (no sample cards,
    /// design D5 of add-account-panel-and-ai-availability), and, for a refusal that says something about the key,
    /// tells the key states (design D4 there). A job that already ended stays as it is.
    /// </summary>
    private void Fail(GenerationJob job, GenerationFailureKind kind, string message, Action<int> log,
        string? apiKey = null, AiCallRefusal? refusal = null)
    {
        if (apiKey is not null && refusal is { } r)
        {
            _availability.Report(apiKey, r);
        }

        job.TryFinish(GenerationStatusEnum.Failed, kind, message, log);
    }

    public Task<GenerationStatusDto> GetStatusAsync(Guid jobId, CancellationToken ct = default)
    {
        if (!_jobs.TryGetValue(jobId, out var job))
        {
            throw new GenerationException($"Generation job {jobId} not found", GenerationStatusEnum.Failed);
        }

        return Task.FromResult(job.Snapshot());
    }

    public Task<GenerationStatusDto?> CancelAsync(Guid jobId, CancellationToken ct = default)
    {
        if (!_jobs.TryGetValue(jobId, out var job))
        {
            return Task.FromResult<GenerationStatusDto?>(null);
        }

        CancelJob(job);
        return Task.FromResult<GenerationStatusDto?>(job.Snapshot());
    }

    /// <summary>
    /// Makes a running job final as canceled, logs it, and then cancels its token, which closes the AI's answer.
    /// The token is cancelled outside the job's lock, because cancellation runs the work's callbacks.
    /// </summary>
    private void CancelJob(GenerationJob job)
    {
        if (job.TryFinish(GenerationStatusEnum.Canceled, null, null,
                count => Log.GenerationCancelled(_logger, job.Id, job.Command.UserId, count, job.ElapsedMs)))
        {
            job.Cancellation.Cancel();
        }
    }

    /// <summary>The circuit ended: its running generations stop, so no answer goes on being written and paid for.</summary>
    public void Dispose()
    {
        foreach (var job in _jobs.Values)
        {
            CancelJob(job);
        }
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

    /// <summary>
    /// One generation. Its state and proposals change only under its lock, and a final state (completed, failed,
    /// canceled) is never left, so a reader always gets a consistent snapshot and a cancel is never overwritten.
    /// </summary>
    private sealed class GenerationJob
    {
        private readonly object _gate = new();
        private readonly Stopwatch _elapsed = Stopwatch.StartNew();
        private ImmutableList<FlashcardProposalDto> _proposals = ImmutableList<FlashcardProposalDto>.Empty;
        private GenerationStatusEnum _status = GenerationStatusEnum.Queued;
        private string? _error;
        private GenerationFailureKind? _failureKind;

        public GenerationJob(Guid id, DateTime queuedAt, StartGenerationCommand command)
        {
            Id = id;
            QueuedAt = queuedAt;
            Command = command;
        }

        public Guid Id { get; }
        public DateTime QueuedAt { get; }
        public StartGenerationCommand Command { get; }
        public CancellationTokenSource Cancellation { get; } = new();
        public long ElapsedMs => _elapsed.ElapsedMilliseconds;

        private bool IsFinal => _status is GenerationStatusEnum.Completed or GenerationStatusEnum.Failed
            or GenerationStatusEnum.Canceled;

        public bool TryStart()
        {
            lock (_gate)
            {
                if (_status != GenerationStatusEnum.Queued)
                {
                    return false;
                }
                _status = GenerationStatusEnum.Generating;
                return true;
            }
        }

        public bool TryAdd(FlashcardProposalDto proposal)
        {
            lock (_gate)
            {
                if (IsFinal)
                {
                    return false;
                }
                _proposals = _proposals.Add(proposal);
                return true;
            }
        }

        /// <summary>
        /// Ends the job unless it already ended; <paramref name="log"/> gets the number of proposals and runs just
        /// before the state changes.
        /// </summary>
        public bool TryFinish(GenerationStatusEnum status, GenerationFailureKind? failureKind, string? error, Action<int> log)
        {
            lock (_gate)
            {
                if (IsFinal)
                {
                    return false;
                }
                log(_proposals.Count);
                _status = status;
                _failureKind = failureKind;
                _error = error;
                _elapsed.Stop();
                return true;
            }
        }

        public GenerationStatusDto Snapshot()
        {
            lock (_gate)
            {
                return new GenerationStatusDto(Id, _status, _proposals.Count, _proposals, _error, _failureKind,
                    Command.MaxCards);
            }
        }
    }

    /// <summary>
    /// Log events of AI generation (4000 range; change add-log-export, design D5 and D7; the catalog of change
    /// add-application-logging, design D7). Never the source text or the proposals: they are user content. A single
    /// arriving proposal is not logged (change refresh-generate-page-with-live-progress, design D8).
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
            Message = "Generation {JobId} for user {UserId} was refused by OpenRouter or cut short: {FailureKind}, after {ProposalCount} proposals")]
        public static partial void GenerationFailed(ILogger logger, Guid jobId, Guid userId,
            GenerationFailureKind failureKind, int proposalCount);

        [LoggerMessage(EventId = 4005, Level = LogLevel.Error,
            Message = "Generation {JobId} for user {UserId} failed unexpectedly: {FailureKind}, after {ProposalCount} proposals")]
        public static partial void GenerationFailedUnexpectedly(ILogger logger, Exception exception, Guid jobId,
            Guid userId, GenerationFailureKind failureKind, int proposalCount);

        [LoggerMessage(EventId = 4006, Level = LogLevel.Information,
            Message = "Generation {JobId} for user {UserId} was cancelled after {ProposalCount} proposals in {ElapsedMs} ms")]
        public static partial void GenerationCancelled(ILogger logger, Guid jobId, Guid userId, int proposalCount,
            long elapsedMs);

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
