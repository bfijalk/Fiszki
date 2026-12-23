using Microsoft.Extensions.Logging;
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

public partial class UserService : IUserService
{
    /// <summary>Shown when the address of a registration already has an account.</summary>
    public const string EmailTakenMessage = "An account with this email address already exists.";

    private readonly FiszkiDbContext _db;
    private readonly IValidator<RegisterUserCommand> _registerValidator;
    private readonly IValidator<LoginCommand> _loginValidator;
    private readonly ILoginAttemptLimiter _loginAttemptLimiter;
    private readonly IValidator<ChangePasswordCommand> _changePasswordValidator;
    private readonly TimeProvider _time;
    private readonly ILogger<UserService> _logger;

    public UserService(
        FiszkiDbContext db,
        IValidator<RegisterUserCommand> registerValidator,
        IValidator<LoginCommand> loginValidator,
        ILoginAttemptLimiter loginAttemptLimiter,
        IValidator<ChangePasswordCommand> changePasswordValidator,
        TimeProvider time,
        ILogger<UserService> logger)
    {
        _db = db;
        _registerValidator = registerValidator;
        _loginValidator = loginValidator;
        _loginAttemptLimiter = loginAttemptLimiter;
        _changePasswordValidator = changePasswordValidator;
        _time = time;
        _logger = logger;
    }

    public async Task<UserDto> RegisterAsync(RegisterUserCommand command, CancellationToken ct = default)
    {
        if (command is null) throw new ArgumentNullException(nameof(command));
        var vr = await _registerValidator.ValidateAsync(new ValidationContext<RegisterUserCommand>(command), ct);
        if (!vr.IsValid)
        {
            Log.RegistrationRefused(_logger, RegistrationRefusal.InvalidInput, EmailMasker.MaskForLog(command.Email));
            throw new ValidationException("Validation failed", vr.Errors);
        }
        var normalizedEmail = command.Email.ToLowerInvariant();
        var existing = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Email.ToLower() == normalizedEmail, ct);
        if (existing != null)
        {
            Log.RegistrationRefused(_logger, RegistrationRefusal.EmailTaken, EmailMasker.MaskForLog(command.Email));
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
        Log.UserRegistered(_logger, entity.Id, EmailMasker.MaskForLog(entity.Email));
        return entity.ToDto();
    }

    public async Task<UserDto> LoginAsync(LoginCommand command, CancellationToken ct = default)
    {
        if (command is null) throw new ArgumentNullException(nameof(command));
        var vr = await _loginValidator.ValidateAsync(new ValidationContext<LoginCommand>(command), ct);
        if (!vr.IsValid)
        {
            Log.SignInRefused(_logger, SignInRefusal.InvalidInput, EmailMasker.MaskForLog(command.Email), null);
            throw new ValidationException("Validation failed", vr.Errors);
        }
        // A blocked email is refused before the password is checked, even if it is correct.
        if (_loginAttemptLimiter.IsBlocked(command.Email))
        {
            Log.SignInRefused(_logger, SignInRefusal.Throttled, EmailMasker.MaskForLog(command.Email), null);
            throw new TooManyAttemptsException();
        }
        var normalizedEmail = command.Email.ToLowerInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == normalizedEmail, ct);
        if (user == null)
        {
            // Unknown emails count like known ones, so the limit does not reveal which accounts exist.
            Log.SignInRefused(_logger, SignInRefusal.UnknownAccount, EmailMasker.MaskForLog(command.Email), null);
            _loginAttemptLimiter.RecordFailure(command.Email);
            throw new UnauthorizedDomainException("Invalid credentials");
        }
        if (!BCrypt.Net.BCrypt.Verify(command.Password, user.PasswordHash))
        {
            Log.SignInRefused(_logger, SignInRefusal.WrongPassword, EmailMasker.MaskForLog(command.Email), user.Id);
            _loginAttemptLimiter.RecordFailure(command.Email);
            throw new UnauthorizedDomainException("Invalid credentials");
        }
        if (!user.IsActive)
        {
            Log.SignInRefused(_logger, SignInRefusal.InactiveAccount, EmailMasker.MaskForLog(command.Email), user.Id);
            _loginAttemptLimiter.RecordFailure(command.Email);
            throw new UnauthorizedDomainException("Account inactive");
        }
        _loginAttemptLimiter.Reset(command.Email);
        Log.UserSignedIn(_logger, user.Id);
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
            Log.PasswordChangeRefused(_logger, command.UserId, PasswordChangeRefusal.InvalidInput);
            throw new ValidationException("Validation failed", vr.Errors);
        }

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == command.UserId, ct);
        if (user is null)
        {
            Log.PasswordChangeRefused(_logger, command.UserId, PasswordChangeRefusal.UnknownAccount);
            throw new DomainNotFoundException("User not found");
        }

        // The current password is checked like a sign-in (spec login-throttling, "One limit for every sign-in page").
        if (_loginAttemptLimiter.IsBlocked(user.Email))
        {
            Log.PasswordChangeRefused(_logger, user.Id, PasswordChangeRefusal.Throttled);
            throw new TooManyAttemptsException();
        }

        if (!BCrypt.Net.BCrypt.Verify(command.CurrentPassword, user.PasswordHash))
        {
            Log.PasswordChangeRefused(_logger, user.Id, PasswordChangeRefusal.WrongCurrentPassword);
            _loginAttemptLimiter.RecordFailure(user.Email);
            throw new InvalidCurrentPasswordException();
        }

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(command.NewPassword, workFactor: 12);
        user.UpdatedAt = _time.GetUtcNow().UtcDateTime;
        await _db.SaveChangesAsync(ct);
        _loginAttemptLimiter.Reset(user.Email);
        Log.PasswordChanged(_logger, user.Id);
    }

    public Task<bool> IsActiveAsync(Guid userId, CancellationToken ct = default) =>
        // No tracking: the answer must reflect the database now, e.g. a user deactivated a moment ago.
        _db.Users.AsNoTracking().AnyAsync(u => u.Id == userId && u.IsActive, ct);

    /// <summary>Why a registration was refused; the names are part of the event (design D2).</summary>
    private enum RegistrationRefusal { InvalidInput, EmailTaken }

    /// <summary>Why a sign-in was refused; the names are part of the event (design D2).</summary>
    private enum SignInRefusal { InvalidInput, UnknownAccount, WrongPassword, InactiveAccount, Throttled }

    /// <summary>Why a password change was refused; the names are part of the event (design D2).</summary>
    private enum PasswordChangeRefusal { InvalidInput, UnknownAccount, WrongCurrentPassword, Throttled }

    /// <summary>
    /// Log events of accounts and sign-in (2000 range; change add-application-logging, design D7). An address only
    /// masked, never a password (change add-log-export, design D6).
    /// </summary>
    private static partial class Log
    {
        [LoggerMessage(EventId = 2001, Level = LogLevel.Information, Message = "User {UserId} registered as {MaskedEmail}")]
        public static partial void UserRegistered(ILogger logger, Guid userId, string maskedEmail);

        [LoggerMessage(EventId = 2002, Level = LogLevel.Warning, Message = "Registration as {MaskedEmail} refused: {Reason}")]
        public static partial void RegistrationRefused(ILogger logger, RegistrationRefusal reason, string maskedEmail);

        [LoggerMessage(EventId = 2003, Level = LogLevel.Information, Message = "User {UserId} signed in")]
        public static partial void UserSignedIn(ILogger logger, Guid userId);

        [LoggerMessage(EventId = 2004, Level = LogLevel.Warning,
            Message = "Sign-in as {MaskedEmail} refused: {Reason} (user {UserId})")]
        public static partial void SignInRefused(ILogger logger, SignInRefusal reason, string maskedEmail, Guid? userId);

        [LoggerMessage(EventId = 2007, Level = LogLevel.Information, Message = "User {UserId} changed their password")]
        public static partial void PasswordChanged(ILogger logger, Guid userId);

        [LoggerMessage(EventId = 2008, Level = LogLevel.Warning, Message = "Password change of user {UserId} refused: {Reason}")]
        public static partial void PasswordChangeRefused(ILogger logger, Guid userId, PasswordChangeRefusal reason);
    }
}
