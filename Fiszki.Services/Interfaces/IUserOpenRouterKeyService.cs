using Fiszki.Services.Models.Account;

namespace Fiszki.Services.Interfaces;

/// <summary>The user's own OpenRouter key on the Account page (spec account-settings; design D9).</summary>
public interface IUserOpenRouterKeyService
{
    /// <summary>What the Account page shows about the user's key; never the key itself.</summary>
    Task<OwnOpenRouterKey> GetAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Removes spaces around the key, refuses an empty or too long one, checks it with OpenRouter and, unless
    /// OpenRouter rejects it, stores it encrypted in place of any earlier key.
    /// </summary>
    Task<SaveOwnKeyOutcome> SaveAsync(Guid userId, string? key, CancellationToken ct = default);

    /// <summary>Deletes the user's saved key; from then on the application's key, if any, is used.</summary>
    Task RemoveAsync(Guid userId, CancellationToken ct = default);
}
