using Fiszki.Database;
using Fiszki.Database.Entities;
using Fiszki.Services.Services;
using Fiszki.Services.Validation;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fiszki.DatabaseTests;

/// <summary>Users and flashcards of one test; addresses are unique, so tests on the shared database do not meet.</summary>
internal static class TestData
{
    public static readonly DateTime Start = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    public static string NewEmail(string localPart = "user") => $"{localPart}.{Guid.NewGuid():N}@example.com";

    public static User AddUser(FiszkiDbContext db, string? email = null, bool active = true, DateTime? createdAt = null)
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            Email = email ?? NewEmail(),
            PasswordHash = "not-a-real-hash",
            IsActive = active,
            CreatedAt = createdAt ?? Start,
            UpdatedAt = createdAt ?? Start,
        };
        db.Users.Add(user);
        return user;
    }

    public static Flashcard AddCard(FiszkiDbContext db, User user, DateTime createdAt, DateTime? archivedAt = null,
        CreationSource source = CreationSource.Manual)
    {
        var card = new Flashcard
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            FrontContent = "Question " + createdAt.Ticks,
            BackContent = "Answer",
            CreationSource = source,
            CreatedAt = createdAt,
            UpdatedAt = archivedAt ?? createdAt,
            ArchivedAt = archivedAt,
        };
        db.Flashcards.Add(card);
        return card;
    }

    public static FlashcardService FlashcardService(FiszkiDbContext db) => new(
        db, new CreateFlashcardCommandValidator(), new UpdateFlashcardCommandValidator(),
        NullLogger<FlashcardService>.Instance);

    public static UserService UserService(FiszkiDbContext db) => new(
        db, new RegisterUserCommandValidator(), new LoginCommandValidator(),
        new LoginAttemptLimiter(TimeProvider.System, NullLogger<LoginAttemptLimiter>.Instance),
        new ChangePasswordCommandValidator(), TimeProvider.System, NullLogger<UserService>.Instance);
}
