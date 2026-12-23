using BCrypt.Net;
using FluentValidation;
using Fiszki.Database;
using Fiszki.Services.Commands;
using Fiszki.Services.Exceptions;
using Fiszki.Services.Interfaces;
using Fiszki.Services.Mapping;
using Fiszki.Services.Models;
using Microsoft.EntityFrameworkCore;
using UserEntity = Fiszki.Database.Entities.User;

namespace Fiszki.Services.Services;

public class UserService : IUserService
{
    /// <summary>Shown when the address of a registration already has an account.</summary>
    public const string EmailTakenMessage = "An account with this email address already exists.";

    private readonly FiszkiDbContext _db;
    private readonly IValidator<RegisterUserCommand> _registerValidator;
    private readonly IValidator<LoginCommand> _loginValidator;
    private readonly ILoginAttemptLimiter _loginAttemptLimiter;
    private readonly IValidator<ChangePasswordCommand> _changePasswordValidator;
    private readonly TimeProvider _time;

    public UserService(
        FiszkiDbContext db,
        IValidator<RegisterUserCommand> registerValidator,
        IValidator<LoginCommand> loginValidator,
        ILoginAttemptLimiter loginAttemptLimiter,
        IValidator<ChangePasswordCommand> changePasswordValidator,
        TimeProvider time)
    {
        _db = db;
        _registerValidator = registerValidator;
        _loginValidator = loginValidator;
        _loginAttemptLimiter = loginAttemptLimiter;
        _changePasswordValidator = changePasswordValidator;
        _time = time;
    }

    public async Task<UserDto> RegisterAsync(RegisterUserCommand command, CancellationToken ct = default)
    {
        if (command is null) throw new ArgumentNullException(nameof(command));
        var vr = await _registerValidator.ValidateAsync(new ValidationContext<RegisterUserCommand>(command), ct);
        if (!vr.IsValid)
        {
            throw new ValidationException("Validation failed", vr.Errors);
        }
        var normalizedEmail = command.Email.ToLowerInvariant();
        var existing = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Email.ToLower() == normalizedEmail, ct);
        if (existing != null)
        {
            // No address in the message: exception messages reach the logs (change add-log-export, design D7). The
            // registration page shows this text, and the user knows which address they typed.
            throw new ConflictException(EmailTakenMessage);
        }
        var hash = BCrypt.Net.BCrypt.HashPassword(command.Password, workFactor: 12);
        var entity = new UserEntity
        {
            Id = Guid.NewGuid(),
            Email = command.Email, // keep original casing as tests expect
            PasswordHash = hash,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            IsActive = true
        };
        _db.Users.Add(entity);
        await _db.SaveChangesAsync(ct);
        return entity.ToDto();
    }

    public async Task<UserDto> LoginAsync(LoginCommand command, CancellationToken ct = default)
    {
        if (command is null) throw new ArgumentNullException(nameof(command));
        var vr = await _loginValidator.ValidateAsync(new ValidationContext<LoginCommand>(command), ct);
        if (!vr.IsValid)
        {
            throw new ValidationException("Validation failed", vr.Errors);
        }
        // A blocked email is refused before the password is checked, even if it is correct.
        if (_loginAttemptLimiter.IsBlocked(command.Email))
        {
            throw new TooManyAttemptsException();
        }
        var normalizedEmail = command.Email.ToLowerInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == normalizedEmail, ct);
        if (user == null)
        {
            // Unknown emails count like known ones, so the limit does not reveal which accounts exist.
            _loginAttemptLimiter.RecordFailure(command.Email);
            throw new UnauthorizedDomainException("Invalid credentials");
        }
        if (!BCrypt.Net.BCrypt.Verify(command.Password, user.PasswordHash))
        {
            _loginAttemptLimiter.RecordFailure(command.Email);
            throw new UnauthorizedDomainException("Invalid credentials");
        }
        if (!user.IsActive)
        {
            _loginAttemptLimiter.RecordFailure(command.Email);
            throw new UnauthorizedDomainException("Account inactive");
        }
        _loginAttemptLimiter.Reset(command.Email);
        return user.ToDto();
    }

    public async Task<UserDto> GetByIdAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _db.Users.FindAsync(new object[] { userId }, ct);
        if (user == null)
        {
            throw new DomainNotFoundException("User not found");
        }
        return user.ToDto();
    }

    public async Task ChangePasswordAsync(ChangePasswordCommand command, CancellationToken ct = default)
    {
        if (command is null) throw new ArgumentNullException(nameof(command));

        // Rules first: a refused new password is not a guess of the current one, so it is not counted.
        var vr = await _changePasswordValidator.ValidateAsync(new ValidationContext<ChangePasswordCommand>(command), ct);
        if (!vr.IsValid)
        {
            throw new ValidationException("Validation failed", vr.Errors);
        }

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == command.UserId, ct)
                   ?? throw new DomainNotFoundException("User not found");

        // The current password is checked like a sign-in (spec login-throttling, "One limit for every sign-in page").
        if (_loginAttemptLimiter.IsBlocked(user.Email))
        {
            throw new TooManyAttemptsException();
        }

        if (!BCrypt.Net.BCrypt.Verify(command.CurrentPassword, user.PasswordHash))
        {
            _loginAttemptLimiter.RecordFailure(user.Email);
            throw new InvalidCurrentPasswordException();
        }

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(command.NewPassword, workFactor: 12);
        user.UpdatedAt = _time.GetUtcNow().UtcDateTime;
        await _db.SaveChangesAsync(ct);
        _loginAttemptLimiter.Reset(user.Email);
    }

    public Task<bool> IsActiveAsync(Guid userId, CancellationToken ct = default) =>
        // No tracking: the answer must reflect the database now, e.g. a user deactivated a moment ago.
        _db.Users.AsNoTracking().AnyAsync(u => u.Id == userId && u.IsActive, ct);
}
