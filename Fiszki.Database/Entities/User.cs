namespace Fiszki.Database.Entities;

public enum UserRole
{
    Basic = 0,
    Admin = 1
}

public class User
{
    public Guid Id { get; set; }
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public UserRole Role { get; set; } = UserRole.Basic;
    public bool IsActive { get; set; } = true;
    public int TotalCardsGenerated { get; set; }
    public int TotalCardsAccepted { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// The user's own OpenRouter API key, encrypted (design D7), or null when the user has not saved one.
    /// </summary>
    public string? OpenRouterKeyEncrypted { get; set; }

    /// <summary>
    /// The last four characters of the saved key, kept so the Account page can show it shortened without
    /// decrypting it; null when no key is saved.
    /// </summary>
    public string? OpenRouterKeyLastFour { get; set; }

    public ICollection<Flashcard> Flashcards { get; set; } = new List<Flashcard>();
    public ICollection<LearningProgress> LearningProgressEntries { get; set; } = new List<LearningProgress>();
}
