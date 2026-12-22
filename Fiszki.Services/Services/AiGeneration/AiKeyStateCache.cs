using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Fiszki.Services.Models.AiGeneration;

namespace Fiszki.Services.Services.AiGeneration;

/// <summary>
/// Remembers the state of each OpenRouter key for a limited time, shared by every user and request of the website
/// (design D4). Entries are keyed by the SHA-256 hash of the key, never by the key itself, so the application's key
/// is checked once for everybody and a changed user key simply misses.
/// </summary>
public sealed class AiKeyStateCache
{
    /// <summary>How long a definite answer (available, rejected, no credits) is kept.</summary>
    public static readonly TimeSpan DefiniteLifetime = TimeSpan.FromMinutes(10);

    /// <summary>How long an unknown state is kept before the key is checked again.</summary>
    public static readonly TimeSpan UnknownLifetime = TimeSpan.FromMinutes(1);

    private readonly ConcurrentDictionary<string, (AiKeyState State, DateTimeOffset Until)> _entries = new();
    private readonly TimeProvider _time;

    public AiKeyStateCache(TimeProvider time) => _time = time;

    public bool TryGet(string key, out AiKeyState state)
    {
        if (_entries.TryGetValue(Hash(key), out var entry) && entry.Until > _time.GetUtcNow())
        {
            state = entry.State;
            return true;
        }

        state = default;
        return false;
    }

    public void Set(string key, AiKeyState state)
    {
        var lifetime = state == AiKeyState.Unknown ? UnknownLifetime : DefiniteLifetime;
        _entries[Hash(key)] = (state, _time.GetUtcNow() + lifetime);
    }

    public void Forget(string key) => _entries.TryRemove(Hash(key), out _);

    private static string Hash(string key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
}
