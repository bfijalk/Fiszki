using Fiszki.Services.Models;

namespace Fiszki.Services.Interfaces;

/// <summary>
/// Reads all flashcards of the caller, or of a user chosen by email, under the rule "your own flashcards, or
/// anyone's for an administrator" (spec mcp-flashcards-tool; design D6 of change add-mcp-server).
/// </summary>
public interface IUserFlashcardsService
{
    /// <summary>
    /// Returns the flashcards of the user with the given email, or the caller's own when the email is null,
    /// empty or blank.
    /// </summary>
    /// <exception cref="Exceptions.DomainNotFoundException">
    /// The caller is not a user, no user has the email, or it belongs to another user and the caller is not
    /// an administrator. The last two cases are indistinguishable on purpose.
    /// </exception>
    Task<UserFlashcardsDto> GetByEmailAsync(Guid callerId, string? email, CancellationToken ct = default);
}
