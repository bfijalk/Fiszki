using Fiszki.Database;
using Fiszki.Services.Exceptions;
using Fiszki.Services.Interfaces;
using Fiszki.Services.Models.Account;
using Fiszki.Services.Models.AiGeneration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Fiszki.Services.Services;

/// <summary>
/// Saves, shows and removes the user's own OpenRouter key (spec account-settings; design D8, D9). The key is stored
/// only encrypted, with its last four characters kept for display; it is never logged.
/// </summary>
public sealed partial class UserOpenRouterKeyService : IUserOpenRouterKeyService
{
    private readonly FiszkiDbContext _db;
    private readonly IUserSecretProtector _protector;
    private readonly IAiGenerationAvailability _availability;
    private readonly TimeProvider _time;
    private readonly ILogger<UserOpenRouterKeyService> _logger;

    public UserOpenRouterKeyService(
        FiszkiDbContext db,
        IUserSecretProtector protector,
        IAiGenerationAvailability availability,
        TimeProvider time,
        ILogger<UserOpenRouterKeyService> logger)
    {
        _db = db;
        _protector = protector;
        _availability = availability;
        _time = time;
        _logger = logger;
    }

    public async Task<OwnOpenRouterKey> GetAsync(Guid userId, CancellationToken ct = default)
    {
        var stored = await _db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.OpenRouterKeyEncrypted, u.OpenRouterKeyLastFour })
            .FirstOrDefaultAsync(ct)
            ?? throw new DomainNotFoundException($"User {userId} not found");

        if (!_protector.IsAvailable)
        {
            return new OwnOpenRouterKey(false, false, null, false, null);
        }

        if (stored.OpenRouterKeyEncrypted is null)
        {
            return new OwnOpenRouterKey(true, false, null, false, null);
        }

        if (!_protector.TryUnprotect(userId, stored.OpenRouterKeyEncrypted, out var key))
        {
            AccountLog.OwnKeyUnreadable(_logger, userId);
            return new OwnOpenRouterKey(true, false, null, true, null);
        }

        return new OwnOpenRouterKey(true, true, stored.OpenRouterKeyLastFour, false, await _availability.GetKeyStateAsync(key, ct));
    }

    public async Task<SaveOwnKeyOutcome> SaveAsync(Guid userId, string? key, CancellationToken ct = default)
    {
        key = key?.Trim() ?? string.Empty;
        if (key.Length == 0)
        {
            Log.OwnKeyRefused(_logger, userId, OwnKeyRefusal.Empty);
            return SaveOwnKeyOutcome.Empty;
        }

        if (key.Length > OwnOpenRouterKeyRules.MaxLength)
        {
            Log.OwnKeyRefused(_logger, userId, OwnKeyRefusal.TooLong);
            return SaveOwnKeyOutcome.TooLong;
        }

        if (!_protector.IsAvailable)
        {
            Log.OwnKeyRefused(_logger, userId, OwnKeyRefusal.ProtectionUnavailable);
            return SaveOwnKeyOutcome.ProtectionUnavailable;
        }

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
                   ?? throw new DomainNotFoundException($"User {userId} not found");

        var state = await _availability.CheckKeyNowAsync(key, ct);
        if (state == AiKeyState.Rejected)
        {
            Log.OwnKeyRefused(_logger, userId, OwnKeyRefusal.RejectedByOpenRouter);
            return SaveOwnKeyOutcome.Rejected;
        }

        user.OpenRouterKeyEncrypted = _protector.Protect(userId, key);
        user.OpenRouterKeyLastFour = key.Length <= 4 ? key : key[^4..];
        user.UpdatedAt = _time.GetUtcNow().UtcDateTime;
        await _db.SaveChangesAsync(ct);
        Log.OwnKeySaved(_logger, userId, state);

        return state switch
        {
            AiKeyState.NoCredits => SaveOwnKeyOutcome.SavedNoCredits,
            AiKeyState.Unknown => SaveOwnKeyOutcome.SavedUnchecked,
            _ => SaveOwnKeyOutcome.SavedWorking
        };
    }

    public async Task RemoveAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
                   ?? throw new DomainNotFoundException($"User {userId} not found");

        user.OpenRouterKeyEncrypted = null;
        user.OpenRouterKeyLastFour = null;
        user.UpdatedAt = _time.GetUtcNow().UtcDateTime;
        await _db.SaveChangesAsync(ct);
        Log.OwnKeyRemoved(_logger, userId);
    }

    /// <summary>Why a key was not saved; the names are part of the event (design D2).</summary>
    private enum OwnKeyRefusal { Empty, TooLong, ProtectionUnavailable, RejectedByOpenRouter }

    /// <summary>
    /// Log events of accounts (2000 range; change add-application-logging, design D7). Never the key, not even its
    /// last characters.
    /// </summary>
    private static partial class Log
    {
        [LoggerMessage(EventId = 2009, Level = LogLevel.Information,
            Message = "User {UserId} saved their own OpenRouter key ({KeyState})")]
        public static partial void OwnKeySaved(ILogger logger, Guid userId, AiKeyState keyState);

        [LoggerMessage(EventId = 2010, Level = LogLevel.Warning,
            Message = "User {UserId} could not save their own OpenRouter key: {Reason}")]
        public static partial void OwnKeyRefused(ILogger logger, Guid userId, OwnKeyRefusal reason);

        [LoggerMessage(EventId = 2011, Level = LogLevel.Information, Message = "User {UserId} removed their own OpenRouter key")]
        public static partial void OwnKeyRemoved(ILogger logger, Guid userId);
    }
}
