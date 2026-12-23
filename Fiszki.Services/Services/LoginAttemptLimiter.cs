using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using Fiszki.Services.Interfaces;

namespace Fiszki.Services.Services;

/// <summary>
/// In-memory failed sign-in limit: 5 failures for one email within 15 minutes block that email for
/// 15 minutes. Registered as a singleton, so it covers the Login page and the OAuth sign-in page of one
/// app instance. It resets when the app restarts (design D8).
/// </summary>
public sealed partial class LoginAttemptLimiter : ILoginAttemptLimiter
{
    public const int MaxFailures = 5;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan BlockDuration = TimeSpan.FromMinutes(15);

    /// <summary>Above this many tracked emails, entries with nothing left to remember are dropped.</summary>
    private const int PruneThreshold = 10_000;

    private readonly TimeProvider _time;
    private readonly ILogger<LoginAttemptLimiter> _logger;
    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    public LoginAttemptLimiter(TimeProvider time, ILogger<LoginAttemptLimiter> logger)
    {
        _time = time;
        _logger = logger;
    }

    public bool IsBlocked(string email)
    {
        if (!_entries.TryGetValue(Key(email), out var entry)) return false;
        lock (entry)
        {
            return entry.BlockedUntil > _time.GetUtcNow();
        }
    }

    public void RecordFailure(string email)
    {
        var now = _time.GetUtcNow();
        var entry = _entries.GetOrAdd(Key(email), _ => new Entry());
        var blockStarted = false;
        lock (entry)
        {
            if (entry.BlockedUntil > now) return; // attempts while blocked do not extend the block

            DropOldFailures(entry, now);
            entry.Failures.Enqueue(now);
            if (entry.Failures.Count >= MaxFailures)
            {
                entry.BlockedUntil = now + BlockDuration;
                entry.Failures.Clear(); // after the block the email starts from zero
                blockStarted = true;
            }
        }

        if (blockStarted)
        {
            // The only key is the address, so it is masked (change add-log-export, design D6). No threshold or
            // duration in the message: the code holds them.
            Log.SignInThrottlingStarted(_logger, EmailMasker.MaskForLog(email));
        }

        if (_entries.Count > PruneThreshold) Prune(now);
    }

    public void Reset(string email) => _entries.TryRemove(Key(email), out _);

    private static string Key(string email) => (email ?? string.Empty).Trim().ToLowerInvariant();

    private static void DropOldFailures(Entry entry, DateTimeOffset now)
    {
        while (entry.Failures.Count > 0 && now - entry.Failures.Peek() >= Window)
        {
            entry.Failures.Dequeue();
        }
    }

    private void Prune(DateTimeOffset now)
    {
        foreach (var (key, entry) in _entries)
        {
            lock (entry)
            {
                DropOldFailures(entry, now);
                if (entry.Failures.Count == 0 && !(entry.BlockedUntil > now))
                {
                    _entries.TryRemove(key, out _);
                }
            }
        }
    }

    private sealed class Entry
    {
        public Queue<DateTimeOffset> Failures { get; } = new();
        public DateTimeOffset? BlockedUntil { get; set; }
    }

    /// <summary>Log events of accounts and sign-in (2000 range; change add-application-logging, design D7).</summary>
    private static partial class Log
    {
        [LoggerMessage(EventId = 2005, Level = LogLevel.Warning,
            Message = "Sign-ins for {MaskedEmail} are blocked for a while after repeated failures")]
        public static partial void SignInThrottlingStarted(ILogger logger, string maskedEmail);
    }
}
