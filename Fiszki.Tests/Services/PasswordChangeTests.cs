using FluentAssertions;
using FluentValidation;
using Fiszki.Database;
using Fiszki.Database.Entities;
using Fiszki.Services.Commands;
using Fiszki.Services.Exceptions;
using Fiszki.Services.Services;
using Fiszki.Services.Validation;
using Fiszki.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Xunit;

namespace Fiszki.Tests.Services;

/// <summary>
/// Spec account-settings, "Change password", "Current password is required", "Rules for the new password"; spec
/// login-throttling, "One limit for every sign-in page"; design D9.
/// </summary>
public class PasswordChangeTests : IDisposable
{
    private const string Email = "user@example.com";
    private const string Current = "Secret123";

    private readonly FiszkiDbContext _db = TestDbContextFactory.CreateInMemoryContext();
    private readonly ManualTimeProvider _clock = new();
    private readonly LoginAttemptLimiter _limiter;
    private readonly UserService _service;
    private readonly Guid _userId = Guid.NewGuid();
    private readonly FakeLogCollector _logs = new();

    public PasswordChangeTests()
    {
        _limiter = new LoginAttemptLimiter(_clock, new FakeLogger<LoginAttemptLimiter>(_logs));
        _service = new UserService(_db, new RegisterUserCommandValidator(), new LoginCommandValidator(), _limiter,
            new ChangePasswordCommandValidator(), _clock, new FakeLogger<UserService>(_logs));
        _db.Users.Add(new User
        {
            Id = _userId,
            Email = Email,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(Current, workFactor: 4),
            IsActive = true,
            UpdatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
        });
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    private Task Change(string current, string next, string? confirm = null) =>
        _service.ChangePasswordAsync(new ChangePasswordCommand(_userId, current, next, confirm ?? next));

    private Task<Fiszki.Services.Models.UserDto> SignIn(string password) => _service.LoginAsync(new LoginCommand(Email, password));

    [Fact]
    public async Task SuccessfulChange_StoresTheNewPassword()
    {
        await Change(Current, "Changed456");

        (await SignIn("Changed456")).Email.Should().Be(Email);
        var signInWithOld = () => SignIn(Current);
        await signInWithOld.Should().ThrowAsync<UnauthorizedDomainException>();
        var user = await _db.Users.AsNoTracking().SingleAsync(u => u.Id == _userId);
        user.UpdatedAt.Should().Be(_clock.GetUtcNow().UtcDateTime);
        user.PasswordHash.Should().NotContain("Changed456");
    }

    [Fact]
    public async Task WrongCurrentPassword_IsRefused_AndChangesNothing()
    {
        var act = () => Change("Wrong999", "Changed456");

        (await act.Should().ThrowAsync<InvalidCurrentPasswordException>())
            .WithMessage("The current password is incorrect.");
        (await SignIn(Current)).Email.Should().Be(Email);
    }

    [Theory]
    [InlineData("a1", "'New Password' must be at least 3 characters.")]
    [InlineData("abcdef", "Password must contain digit")]
    public async Task NewPasswordBreakingARegistrationRule_IsRefused(string next, string message)
    {
        var act = () => Change(Current, next);

        (await act.Should().ThrowAsync<ValidationException>())
            .Which.Errors.Select(e => e.ErrorMessage).Should().Contain(m => m.Contains(message));
        (await SignIn(Current)).Email.Should().Be(Email);
    }

    [Fact]
    public async Task NewPasswordLongerThan128_IsRefused()
    {
        var act = () => Change(Current, new string('a', 128) + "1");

        await act.Should().ThrowAsync<ValidationException>();
    }

    [Fact]
    public async Task ConfirmationThatDiffers_IsRefused()
    {
        var act = () => Change(Current, "Changed456", "Changed457");

        (await act.Should().ThrowAsync<ValidationException>())
            .Which.Errors.Select(e => e.ErrorMessage).Should().Contain("Passwords don't match.");
    }

    [Fact]
    public async Task NewPasswordEqualToTheCurrentOne_IsRefused()
    {
        var act = () => Change(Current, Current);

        (await act.Should().ThrowAsync<ValidationException>())
            .Which.Errors.Select(e => e.ErrorMessage).Should().Contain("The new password must be different from the current one.");
    }

    [Fact]
    public async Task Spaces_AreKeptAsTyped()
    {
        await Change(Current, "new pass1 ");

        (await SignIn("new pass1 ")).Email.Should().Be(Email);
        var withoutSpace = () => SignIn("new pass1");
        await withoutSpace.Should().ThrowAsync<UnauthorizedDomainException>();
    }

    [Fact]
    public async Task WrongCurrentPassword_CountsTowardTheSignInLimit()
    {
        for (var i = 0; i < LoginAttemptLimiter.MaxFailures - 1; i++)
        {
            var signIn = () => SignIn("Wrong999");
            await signIn.Should().ThrowAsync<UnauthorizedDomainException>();
        }

        var change = () => Change("Wrong999", "Changed456");
        await change.Should().ThrowAsync<InvalidCurrentPasswordException>();

        _limiter.IsBlocked(Email).Should().BeTrue("sign-in failures and wrong current passwords add up");
        var signInCorrect = () => SignIn(Current);
        await signInCorrect.Should().ThrowAsync<TooManyAttemptsException>();
    }

    [Fact]
    public async Task WhileBlocked_EvenTheCorrectCurrentPasswordIsRefused()
    {
        for (var i = 0; i < LoginAttemptLimiter.MaxFailures; i++)
        {
            var signIn = () => SignIn("Wrong999");
            await signIn.Should().ThrowAsync<UnauthorizedDomainException>();
        }

        var change = () => Change(Current, "Changed456");

        (await change.Should().ThrowAsync<TooManyAttemptsException>())
            .WithMessage(TooManyAttemptsException.UserMessage);
        _clock.Advance(LoginAttemptLimiter.BlockDuration);
        (await SignIn(Current)).Email.Should().Be(Email, "the password stayed the same");
    }

    [Fact]
    public async Task CorrectCurrentPassword_ClearsTheCount()
    {
        for (var i = 0; i < LoginAttemptLimiter.MaxFailures - 1; i++)
        {
            var signIn = () => SignIn("Wrong999");
            await signIn.Should().ThrowAsync<UnauthorizedDomainException>();
        }

        await Change(Current, "Changed456");
        var oneMoreFailure = () => SignIn("Wrong999");
        await oneMoreFailure.Should().ThrowAsync<UnauthorizedDomainException>();

        _limiter.IsBlocked(Email).Should().BeFalse();
    }

    [Fact]
    public async Task RefusedNewPassword_IsNotCounted()
    {
        for (var i = 0; i < LoginAttemptLimiter.MaxFailures + 2; i++)
        {
            var change = () => Change("Wrong999", "short");
            await change.Should().ThrowAsync<ValidationException>();
        }

        _limiter.IsBlocked(Email).Should().BeFalse("the rules are checked before the current password");
    }

    [Fact]
    public void Command_DoesNotShowThePasswords()
    {
        new ChangePasswordCommand(_userId, "Current-Secret1", "New-Secret2", "New-Secret2").ToString()
            .Should().NotContain("Secret");
    }

    // Spec observability, "Account changes are logged" (change add-application-logging, task 2.1).

    [Fact]
    public async Task ChangedPassword_IsLoggedWithTheAccountId_NeverThePasswords()
    {
        await Change(Current, "Changed456");

        var changed = _logs.GetSnapshot().Should().ContainSingle(r => r.Id.Name == "PasswordChanged").Subject;
        changed.Level.Should().Be(LogLevel.Information);
        changed.GetStructuredStateValue("UserId").Should().Be(_userId.ToString());
        _logs.GetSnapshot().Should().NotContain(r => r.Message.Contains(Current) || r.Message.Contains("Changed456"));
    }

    [Fact]
    public async Task WrongCurrentPassword_IsLoggedAsARefusalWithItsReason()
    {
        var act = () => Change("Wrong999", "Changed456");
        await act.Should().ThrowAsync<InvalidCurrentPasswordException>();

        var refused = _logs.GetSnapshot().Should().ContainSingle(r => r.Id.Name == "PasswordChangeRefused").Subject;
        refused.Level.Should().Be(LogLevel.Warning);
        refused.GetStructuredStateValue("Reason").Should().Be("WrongCurrentPassword");
        refused.GetStructuredStateValue("UserId").Should().Be(_userId.ToString());
    }
}
