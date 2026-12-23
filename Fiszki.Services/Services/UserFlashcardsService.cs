using Fiszki.Database;
using Fiszki.Database.Entities;
using Fiszki.Services.Exceptions;
using Fiszki.Services.Interfaces;
using Fiszki.Services.Mapping;
using Fiszki.Services.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Fiszki.Services.Services;

/// <summary>
/// The access rule of the MCP tool get_user_flashcards: a user reads their own flashcards, an administrator
/// reads anyone's, and for everyone else another user's email behaves exactly like an unknown one
/// (spec mcp-flashcards-tool; design D6 of change add-mcp-server). Read-only.
/// </summary>
public sealed partial class UserFlashcardsService : IUserFlashcardsService
{
    /// <summary>The most flashcards one call returns (spec "Size limit").</summary>
    public const int MaxFlashcards = 1000;

    public const string NotFoundMessage = "No user with this email was found.";

    private readonly FiszkiDbContext _db;
    private readonly ILogger<UserFlashcardsService> _logger;

    public UserFlashcardsService(FiszkiDbContext db, ILogger<UserFlashcardsService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<UserFlashcardsDto> GetByEmailAsync(Guid callerId, string? email, CancellationToken ct = default)
    {
        // The role is read on every call, so a role change applies to the next call.
        var caller = await _db.Users.AsNoTracking()
            .Where(u => u.Id == callerId)
            .Select(u => new { u.Id, u.Email, u.Role })
            .SingleOrDefaultAsync(ct)
            ?? throw new DomainNotFoundException(NotFoundMessage);

        // No email means the caller: the token already says who is asking, so "show my flashcards" needs no
        // email. Otherwise the email is matched ignoring letter case, as the Login page does.
        var normalizedEmail = email?.Trim().ToLowerInvariant();
        var target = string.IsNullOrEmpty(normalizedEmail)
            ? new { caller.Id, caller.Email }
            : await _db.Users.AsNoTracking()
                .Where(u => u.Email.ToLower() == normalizedEmail)
                .Select(u => new { u.Id, u.Email })
                .SingleOrDefaultAsync(ct);

        var isAdmin = caller.Role == UserRole.Admin;
        if (target is null || (target.Id != caller.Id && !isAdmin))
        {
            // The answer stays the same for both, but the log tells them apart; the address only masked.
            Log.UserFlashcardsLookupRefused(_logger, caller.Id,
                target is null ? LookupRefusal.UnknownAccount : LookupRefusal.NotAllowed, EmailMasker.MaskForLog(email));
            throw new DomainNotFoundException(NotFoundMessage);
        }

        if (target.Id != caller.Id)
        {
            // Administrators reading other users' flashcards; ids only, never content.
            Log.AdministratorReadUserFlashcards(_logger, caller.Id, target.Id);
        }

        var owned = _db.Flashcards.AsNoTracking().Where(f => f.UserId == target.Id);
        var total = await owned.CountAsync(ct);
        var archived = await owned.CountAsync(f => f.ArchivedAt != null, ct);
        var newest = await owned
            .OrderByDescending(f => f.CreatedAt)
            .ThenByDescending(f => f.Id)
            .Take(MaxFlashcards)
            .ToListAsync(ct);

        return new UserFlashcardsDto(
            target.Email,
            total,
            total - archived,
            archived,
            total > MaxFlashcards,
            newest.Select(f => f.ToDto()).ToList());
    }

    /// <summary>Why a lookup was refused; the names are part of the event (design D2).</summary>
    private enum LookupRefusal { UnknownAccount, NotAllowed }

    /// <summary>Log events of the MCP server's lookup (6000 range; change add-application-logging, design D7).</summary>
    private static partial class Log
    {
        [LoggerMessage(EventId = 6006, Level = LogLevel.Warning,
            Message = "User {UserId} was refused the flashcards of {MaskedEmail}: {Reason}")]
        public static partial void UserFlashcardsLookupRefused(ILogger logger, Guid userId, LookupRefusal reason,
            string maskedEmail);

        [LoggerMessage(EventId = 6007, Level = LogLevel.Information,
            Message = "Administrator {UserId} read the flashcards of user {TargetUserId} through MCP")]
        public static partial void AdministratorReadUserFlashcards(ILogger logger, Guid userId, Guid targetUserId);
    }
}
