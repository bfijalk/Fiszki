using Fiszki.Services.Commands;
using Fiszki.Services.Models;

namespace Fiszki.Services.Interfaces;

public interface IUserService
{
    Task<UserDto> RegisterAsync(RegisterUserCommand command, CancellationToken ct = default);
    Task<UserDto> LoginAsync(LoginCommand command, CancellationToken ct = default);
    Task<UserDto> GetByIdAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Changes the user's password (spec account-settings, "Change password"). The current password is checked like a
    /// sign-in: a wrong one counts toward the per-email limit, a blocked email is refused, a correct one clears the
    /// count (spec login-throttling).
    /// </summary>
    /// <exception cref="FluentValidation.ValidationException">The new password breaks a rule; nothing is counted.</exception>
    /// <exception cref="Exceptions.TooManyAttemptsException">The email is blocked.</exception>
    /// <exception cref="Exceptions.InvalidCurrentPasswordException">The current password is wrong.</exception>
    Task ChangePasswordAsync(ChangePasswordCommand command, CancellationToken ct = default);

    /// <summary>Whether the user exists and is active; false for an unknown user, never an exception.</summary>
    Task<bool> IsActiveAsync(Guid userId, CancellationToken ct = default);
}

