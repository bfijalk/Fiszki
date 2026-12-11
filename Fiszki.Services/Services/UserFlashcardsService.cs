using FluentValidation;
using FluentValidation.Results;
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
public sealed class UserFlashcardsService : IUserFlashcardsService
{
    /// <summary>The most flashcards one call returns (spec "Size limit").</summary>
    public const int MaxFlashcards = 1000;

    public const string EmailRequiredMessage = "An email is required.";
    public const string NotFoundMessage = "No user with this email was found.";

    private readonly FiszkiDbContext _db;
    private readonly ILogger<UserFlashcardsService> _logger;

    public UserFlashcardsService(FiszkiDbContext db, ILogger<UserFlashcardsService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<UserFlashcardsDto> GetByEmailAsync(Guid callerId, string email, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            throw new ValidationException(EmailRequiredMessage, new[] { new ValidationFailure("email", EmailRequiredMessage) });
        }

        // The role is read on every call, so a role change applies to the next call.
        var caller = await _db.Users.AsNoTracking()
            .Where(u => u.Id == callerId)
            .Select(u => new { u.Id, u.Role })
            .SingleOrDefaultAsync(ct)
            ?? throw new DomainNotFoundException(NotFoundMessage);

        // Email matched ignoring letter case, as the Login page does.
        var normalizedEmail = email.Trim().ToLowerInvariant();
        var target = await _db.Users.AsNoTracking()
            .Where(u => u.Email.ToLower() == normalizedEmail)
            .Select(u => new { u.Id, u.Email })
            .SingleOrDefaultAsync(ct);

        var isAdmin = caller.Role == UserRole.Admin;
        if (target is null || (target.Id != caller.Id && !isAdmin))
        {
            throw new DomainNotFoundException(NotFoundMessage);
        }

        if (target.Id != caller.Id)
        {
            // Audit trail of administrators reading other users' flashcards; ids only, never content.
            _logger.LogInformation(
                "Administrator {AdminId} read the flashcards of user {UserId} through MCP.", caller.Id, target.Id);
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
}
