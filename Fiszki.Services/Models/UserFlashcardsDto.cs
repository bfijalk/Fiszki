namespace Fiszki.Services.Models;

/// <summary>
/// All flashcards of one user, as the MCP tool get_user_flashcards returns them (change add-mcp-server).
/// </summary>
/// <param name="Email">The user's email as stored.</param>
/// <param name="Total">All of the user's flashcards, active and archived.</param>
/// <param name="Active">Flashcards not archived.</param>
/// <param name="Archived">Flashcards marked as learned.</param>
/// <param name="Truncated">True when the user has more than <see cref="Flashcards"/> holds.</param>
/// <param name="Flashcards">At most the newest <c>UserFlashcardsService.MaxFlashcards</c>, newest created first.</param>
public record UserFlashcardsDto(
    string Email,
    int Total,
    int Active,
    int Archived,
    bool Truncated,
    IReadOnlyList<FlashcardDto> Flashcards);
