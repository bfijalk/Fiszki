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
public sealed class UserOpenRouterKeyService : IUserOpenRouterKeyService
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
            return new OwnOpenRouterKey(true, false, null, true, null);
        }

        return new OwnOpenRouterKey(true, true, stored.OpenRouterKeyLastFour, false, await _availability.GetKeyStateAsync(key, ct));
    }

    public async Task<SaveOwnKeyOutcome> SaveAsync(Guid userId, string? key, CancellationToken ct = default)
    {
        key = key?.Trim() ?? string.Empty;
        if (key.Length == 0)
        {
            return SaveOwnKeyOutcome.Empty;
        }

        if (key.Length > OwnOpenRouterKeyRules.MaxLength)
        {
            return SaveOwnKeyOutcome.TooLong;
        }

        if (!_protector.IsAvailable)
        {
            return SaveOwnKeyOutcome.ProtectionUnavailable;
        }

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
                   ?? throw new DomainNotFoundException($"User {userId} not found");

        var state = await _availability.CheckKeyNowAsync(key, ct);
        if (state == AiKeyState.Rejected)
        {
            _logger.LogInformation("User {UserId} tried to save an OpenRouter key that OpenRouter rejected", userId);
            return SaveOwnKeyOutcome.Rejected;
        }

        user.OpenRouterKeyEncrypted = _protector.Protect(userId, key);
        user.OpenRouterKeyLastFour = key.Length <= 4 ? key : key[^4..];
        user.UpdatedAt = _time.GetUtcNow().UtcDateTime;
        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("User {UserId} saved their own OpenRouter key ({State})", userId, state);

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
        _logger.LogInformation("User {UserId} removed their own OpenRouter key", userId);
    }
}
