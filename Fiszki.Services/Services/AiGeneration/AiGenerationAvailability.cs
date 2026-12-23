using Microsoft.Extensions.Logging;
using Fiszki.Database;
using Fiszki.Services.Interfaces;
using Fiszki.Services.Interfaces.OpenRouter;
using Fiszki.Services.Models.AiGeneration;
using Fiszki.Services.Models.OpenRouter;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Fiszki.Services.Services.AiGeneration;

/// <summary>
/// The real key resolution and key states, checked with OpenRouter and remembered in <see cref="AiKeyStateCache"/>
/// (spec ai-generation-availability; design D3, D4).
/// </summary>
public sealed partial class AiGenerationAvailability : IAiGenerationAvailability
{
    private readonly FiszkiDbContext _db;
    private readonly IUserSecretProtector _protector;
    private readonly IOpenRouterChatService _openRouter;
    private readonly AiKeyStateCache _cache;
    private readonly TimeProvider _time;
    private readonly OpenRouterOptions _options;
    private readonly ILogger<AiGenerationAvailability> _logger;

    public AiGenerationAvailability(
        FiszkiDbContext db,
        IUserSecretProtector protector,
        IOpenRouterChatService openRouter,
        AiKeyStateCache cache,
        TimeProvider time,
        IOptions<OpenRouterOptions> options,
        ILogger<AiGenerationAvailability> logger)
    {
        _logger = logger;
        _db = db;
        _protector = protector;
        _openRouter = openRouter;
        _cache = cache;
        _time = time;
        _options = options.Value;
    }

    public async Task<AiAvailability> GetAsync(Guid userId, CancellationToken ct = default)
    {
        var resolved = await ResolveKeyAsync(userId, ct);
        if (resolved.Key is null)
        {
            return new AiAvailability(AiKeyState.NotConfigured, AiKeySource.None);
        }

        return new AiAvailability(await GetKeyStateAsync(resolved.Key, ct), resolved.Source);
    }

    public async Task<ResolvedAiKey> ResolveKeyAsync(Guid userId, CancellationToken ct = default)
    {
        var resolved = await ResolveKey(_db, _protector, _options, userId, ct);
        if (resolved.OwnKeyUnreadable)
        {
            AccountLog.OwnKeyUnreadable(_logger, userId);
        }
        return resolved;
    }

    public async Task<AiKeyState> GetKeyStateAsync(string key, CancellationToken ct = default) =>
        _cache.TryGet(key, out var state) ? state : await CheckKeyNowAsync(key, ct);

    public async Task<AiKeyState> CheckKeyNowAsync(string key, CancellationToken ct = default)
    {
        var state = StateFrom(await _openRouter.CheckKeyAsync(key, ct), _time.GetUtcNow());
        _cache.Set(key, state);
        return state;
    }

    public void Report(string key, AiCallRefusal refusal)
    {
        AiKeyState? newState;
        switch (refusal)
        {
            case AiCallRefusal.Unauthorized:
                _cache.Set(key, AiKeyState.Rejected);
                newState = AiKeyState.Rejected;
                break;
            case AiCallRefusal.PaymentRequired:
                _cache.Set(key, AiKeyState.NoCredits);
                newState = AiKeyState.NoCredits;
                break;
            default:
                // A 403 may be the moderation of one text, not a key problem: forget the state and check again.
                _cache.Forget(key);
                newState = null;
                break;
        }

        // Neither the key nor its hash: the refusal and what it did to the cached state (design D7).
        Log.AiKeyStateReported(_logger, refusal, newState);
    }

    /// <summary>
    /// The user's own key when saved and readable, otherwise the application's key, otherwise none (spec "Key used
    /// for a user"). Shared with the fake availability, which resolves keys the same way.
    /// </summary>
    internal static async Task<ResolvedAiKey> ResolveKey(
        FiszkiDbContext db, IUserSecretProtector protector, OpenRouterOptions options, Guid userId, CancellationToken ct)
    {
        var stored = await db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.OpenRouterKeyEncrypted)
            .FirstOrDefaultAsync(ct);

        var ownKeyUnreadable = false;
        if (stored is not null)
        {
            if (protector.TryUnprotect(userId, stored, out var ownKey))
            {
                return new ResolvedAiKey(ownKey, AiKeySource.User, false);
            }

            ownKeyUnreadable = true;
        }

        return string.IsNullOrWhiteSpace(options.ApiKey)
            ? new ResolvedAiKey(null, AiKeySource.None, ownKeyUnreadable)
            : new ResolvedAiKey(options.ApiKey, AiKeySource.Application, ownKeyUnreadable);
    }

    /// <summary>
    /// 401 or a past expiry: rejected; a spending limit with nothing left, or 402: no credits; other accepted
    /// answers: available; everything else: unknown (design D4).
    /// </summary>
    internal static AiKeyState StateFrom(KeyCheckResult result, DateTimeOffset now) => result.Outcome switch
    {
        KeyCheckOutcome.Unauthorized => AiKeyState.Rejected,
        KeyCheckOutcome.PaymentRequired => AiKeyState.NoCredits,
        KeyCheckOutcome.Accepted when result.ExpiresAt is { } expiresAt && expiresAt <= now => AiKeyState.Rejected,
        KeyCheckOutcome.Accepted when result.LimitRemaining is { } remaining && remaining <= 0 => AiKeyState.NoCredits,
        KeyCheckOutcome.Accepted => AiKeyState.Available,
        _ => AiKeyState.Unknown
    };

    /// <summary>Log events of AI generation (4000 range; change add-application-logging, design D7).</summary>
    private static partial class Log
    {
        [LoggerMessage(EventId = 4010, Level = LogLevel.Information,
            Message = "OpenRouter refused a call ({Refusal}); the key's state is now {NewState}")]
        public static partial void AiKeyStateReported(ILogger logger, AiCallRefusal refusal, AiKeyState? newState);
    }
}
