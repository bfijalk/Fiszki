using Microsoft.Extensions.Logging;
using FluentValidation;
using Fiszki.Database;
using Fiszki.Database.Entities;
using Fiszki.Services.Commands;
using Fiszki.Services.Exceptions;
using Fiszki.Services.Interfaces;
using Fiszki.Services.Mapping;
using Fiszki.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace Fiszki.Services.Services;

public partial class FlashcardService : IFlashcardService
{
    private readonly FiszkiDbContext _db;
    private readonly IValidator<CreateFlashcardCommand> _createValidator;
    private readonly IValidator<UpdateFlashcardCommand> _updateValidator;
    private readonly ILogger<FlashcardService> _logger;

    public FlashcardService(FiszkiDbContext db, IValidator<CreateFlashcardCommand> createValidator,
        IValidator<UpdateFlashcardCommand> updateValidator, ILogger<FlashcardService> logger)
    {
        _db = db;
        _createValidator = createValidator;
        _updateValidator = updateValidator;
        _logger = logger;
    }

    public async Task<FlashcardDto> CreateAsync(Guid userId, CreateFlashcardCommand command, CancellationToken ct = default)
    {
        var vr = await _createValidator.ValidateAsync(new ValidationContext<CreateFlashcardCommand>(command), ct);
        if (!vr.IsValid)
        {
            Log.FlashcardChangeRefused(_logger, userId, null, FlashcardOperation.Create, FlashcardRefusal.InvalidInput);
            throw new ValidationException("Validation failed", vr.Errors);
        }
        var entity = new Flashcard
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            FrontContent = command.FrontContent.Trim(),
            BackContent = command.BackContent.Trim(),
            CreationSource = CreationSource.Manual,
            Tags = command.Tags?.Select(t => t.Trim()).Where(t => !string.IsNullOrWhiteSpace(t)).Distinct(StringComparer.OrdinalIgnoreCase).ToList() ?? new List<string>(),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        _db.Flashcards.Add(entity);
        await _db.SaveChangesAsync(ct);
        Log.FlashcardCreated(_logger, userId, entity.Id);
        return entity.ToDto();
    }

    public async Task<FlashcardDto?> GetAsync(Guid userId, Guid flashcardId, CancellationToken ct = default)
    {
        var entity = await _db.Flashcards.AsNoTracking().FirstOrDefaultAsync(f => f.Id == flashcardId && f.UserId == userId, ct);
        return entity?.ToDto();
    }

    public async Task<IReadOnlyCollection<FlashcardDto>> ListAsync(Guid userId, int skip = 0, int take = 100, FlashcardListState state = FlashcardListState.Active, CancellationToken ct = default)
    {
        take = Math.Clamp(take, 1, 500);
        skip = Math.Max(skip, 0);
        var owned = _db.Flashcards.AsNoTracking().Where(f => f.UserId == userId);
        var query = state == FlashcardListState.Archived
            ? owned.Where(f => f.ArchivedAt != null).OrderByDescending(f => f.ArchivedAt).ThenByDescending(f => f.CreatedAt)
            : owned.Where(f => f.ArchivedAt == null).OrderByDescending(f => f.CreatedAt);
        var list = await query.Skip(skip).Take(take).ToListAsync(ct);
        return list.Select(f => f.ToDto()).ToList();
    }

    public async Task<FlashcardSummaryDto> GetSummaryAsync(Guid userId, CancellationToken ct = default)
    {
        var owned = _db.Flashcards.AsNoTracking().Where(f => f.UserId == userId);
        var total = await owned.CountAsync(ct);
        var ai = await owned.CountAsync(f => f.CreationSource == CreationSource.Ai, ct);
        var archived = await owned.CountAsync(f => f.ArchivedAt != null, ct);
        return new FlashcardSummaryDto(total, ai, total - ai, archived, LearningProgressCalculator.Percent(archived, total));
    }

    public async Task ArchiveAsync(Guid userId, Guid flashcardId, CancellationToken ct = default)
    {
        var entity = await _db.Flashcards.FirstOrDefaultAsync(f => f.Id == flashcardId && f.UserId == userId, ct);
        if (entity == null || entity.ArchivedAt != null)
        {
            // Debug: the service cannot tell a missing or foreign card from one already archived (design D6).
            Log.FlashcardChangeSkipped(_logger, userId, flashcardId, FlashcardOperation.Archive);
            return; // idempotent: missing, foreign or already archived
        }
        var now = DateTime.UtcNow;
        entity.ArchivedAt = now;
        entity.UpdatedAt = now;
        await _db.SaveChangesAsync(ct);
        Log.FlashcardArchived(_logger, userId, flashcardId);
    }

    public async Task RestoreAsync(Guid userId, Guid flashcardId, CancellationToken ct = default)
    {
        var entity = await _db.Flashcards.FirstOrDefaultAsync(f => f.Id == flashcardId && f.UserId == userId, ct);
        if (entity == null || entity.ArchivedAt == null)
        {
            Log.FlashcardChangeSkipped(_logger, userId, flashcardId, FlashcardOperation.Restore);
            return; // idempotent: missing, foreign or not archived
        }
        entity.ArchivedAt = null;
        entity.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        Log.FlashcardRestored(_logger, userId, flashcardId);
    }

    public async Task<FlashcardDto> UpdateAsync(Guid userId, UpdateFlashcardCommand command, CancellationToken ct = default)
    {
        var vr = await _updateValidator.ValidateAsync(new ValidationContext<UpdateFlashcardCommand>(command), ct);
        if (!vr.IsValid)
        {
            Log.FlashcardChangeRefused(_logger, userId, command.FlashcardId, FlashcardOperation.Update, FlashcardRefusal.InvalidInput);
            throw new ValidationException("Validation failed", vr.Errors);
        }
        var entity = await _db.Flashcards.FirstOrDefaultAsync(f => f.Id == command.FlashcardId && f.UserId == userId, ct);
        if (entity == null)
        {
            Log.FlashcardChangeRefused(_logger, userId, command.FlashcardId, FlashcardOperation.Update, FlashcardRefusal.NotFound);
            throw new DomainNotFoundException("Flashcard not found");
        }
        if (command.ExpectedUpdatedAtUtc.HasValue && entity.UpdatedAt.ToUniversalTime() != command.ExpectedUpdatedAtUtc.Value.ToUniversalTime())
        {
            Log.FlashcardChangeRefused(_logger, userId, command.FlashcardId, FlashcardOperation.Update, FlashcardRefusal.Conflict);
            throw new ConflictException("Flashcard has been modified by another operation");
        }
        entity.FrontContent = command.FrontContent.Trim();
        entity.BackContent = command.BackContent.Trim();
        entity.Tags = command.Tags?.Select(t => t.Trim()).Where(t => !string.IsNullOrWhiteSpace(t)).Distinct(StringComparer.OrdinalIgnoreCase).ToList() ?? new List<string>();
        entity.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        Log.FlashcardUpdated(_logger, userId, entity.Id);
        return entity.ToDto();
    }

    public async Task DeleteAsync(Guid userId, Guid flashcardId, CancellationToken ct = default)
    {
        var entity = await _db.Flashcards.FirstOrDefaultAsync(f => f.Id == flashcardId && f.UserId == userId, ct);
        if (entity == null)
        {
            Log.FlashcardChangeSkipped(_logger, userId, flashcardId, FlashcardOperation.Delete);
            return; // idempotent
        }
        _db.Flashcards.Remove(entity);
        await _db.SaveChangesAsync(ct);
        Log.FlashcardDeleted(_logger, userId, flashcardId);
    }

    private enum FlashcardOperation { Create, Update, Archive, Restore, Delete }

    /// <summary>Why a change was refused; the names are part of the event (design D2).</summary>
    private enum FlashcardRefusal { InvalidInput, NotFound, Conflict }

    /// <summary>
    /// Log events of flashcards (3000 range; change add-application-logging, design D7). Ids only, never the text or
    /// the tags of a card.
    /// </summary>
    private static partial class Log
    {
        [LoggerMessage(EventId = 3001, Level = LogLevel.Information, Message = "User {UserId} created flashcard {FlashcardId}")]
        public static partial void FlashcardCreated(ILogger logger, Guid userId, Guid flashcardId);

        [LoggerMessage(EventId = 3002, Level = LogLevel.Information, Message = "User {UserId} edited flashcard {FlashcardId}")]
        public static partial void FlashcardUpdated(ILogger logger, Guid userId, Guid flashcardId);

        [LoggerMessage(EventId = 3003, Level = LogLevel.Information, Message = "User {UserId} archived flashcard {FlashcardId}")]
        public static partial void FlashcardArchived(ILogger logger, Guid userId, Guid flashcardId);

        [LoggerMessage(EventId = 3004, Level = LogLevel.Information, Message = "User {UserId} restored flashcard {FlashcardId}")]
        public static partial void FlashcardRestored(ILogger logger, Guid userId, Guid flashcardId);

        [LoggerMessage(EventId = 3005, Level = LogLevel.Information, Message = "User {UserId} deleted flashcard {FlashcardId}")]
        public static partial void FlashcardDeleted(ILogger logger, Guid userId, Guid flashcardId);

        [LoggerMessage(EventId = 3006, Level = LogLevel.Warning,
            Message = "{Operation} of flashcard {FlashcardId} by user {UserId} refused: {Reason}")]
        public static partial void FlashcardChangeRefused(ILogger logger, Guid userId, Guid? flashcardId,
            FlashcardOperation operation, FlashcardRefusal reason);

        [LoggerMessage(EventId = 3007, Level = LogLevel.Debug,
            Message = "{Operation} of flashcard {FlashcardId} by user {UserId} changed nothing")]
        public static partial void FlashcardChangeSkipped(ILogger logger, Guid userId, Guid flashcardId,
            FlashcardOperation operation);
    }
}
