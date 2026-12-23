using FluentAssertions;
using Fiszki.Database;
using Fiszki.Database.Entities;
using Fiszki.Services.Commands;
using Fiszki.Services.Exceptions;
using Fiszki.Services.Services;
using Fiszki.Services.Validation;
using Fiszki.Tests.Helpers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Xunit;

namespace Fiszki.Tests.Services;

/// <summary>Spec login-throttling, through <see cref="UserService.LoginAsync"/> and the limiter it uses.</summary>
public class LoginThrottlingTests : IDisposable
{
    private const string Password = "Secret123";
    private const string Email = "user@example.com";

    private readonly FiszkiDbContext _db = TestDbContextFactory.CreateInMemoryContext();
    private readonly ManualTimeProvider _clock = new();
    private readonly FakeLogCollector _logs = new();
    private readonly LoginAttemptLimiter _limiter;
    private readonly UserService _service;

    public LoginThrottlingTests()
    {
        _limiter = new LoginAttemptLimiter(_clock, new FakeLogger<LoginAttemptLimiter>(_logs));
        _service = new UserService(_db, new RegisterUserCommandValidator(), new LoginCommandValidator(), _limiter,
            new ChangePasswordCommandValidator(), _clock, new FakeLogger<UserService>(_logs));
        AddUser(Email);
        AddUser("other@example.com");
        AddUser("inactive@example.com", isActive: false);
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task FifthFailureBlocksTheEmail_IgnoringLetterCase()
    {
        await FailTimes(Email, 4);
        _limiter.IsBlocked(Email).Should().BeFalse();

        await Fail("User@Example.com");

        _limiter.IsBlocked(Email).Should().BeTrue();
    }

    [Fact]
    public async Task CorrectPasswordWhileBlocked_IsRefusedWithTheBlockingMessage()
    {
        await FailTimes(Email, 5);

        var act = () => _service.LoginAsync(new LoginCommand(Email, Password));

        (await act.Should().ThrowAsync<TooManyAttemptsException>())
            .WithMessage("Too many failed sign-in attempts. Try again in 15 minutes.");
    }

    [Fact]
    public async Task BlockEndsAfter15Minutes()
    {
        await FailTimes(Email, 5);

        _clock.Advance(TimeSpan.FromMinutes(15));

        var user = await _service.LoginAsync(new LoginCommand(Email, Password));
        user.Email.Should().Be(Email);
    }

    [Fact]
    public async Task AttemptsWhileBlocked_DoNotExtendTheBlock()
    {
        await FailTimes(Email, 5);
        _clock.Advance(TimeSpan.FromMinutes(10));
        await FailBlocked(Email);

        _clock.Advance(TimeSpan.FromMinutes(5));

        _limiter.IsBlocked(Email).Should().BeFalse();
    }

    [Fact]
    public async Task FailuresSpreadOverALongerTime_DoNotBlock()
    {
        await Fail(Email);                         // 20 minutes before the last attempt
        _clock.Advance(TimeSpan.FromMinutes(10));
        await FailTimes(Email, 3);
        _clock.Advance(TimeSpan.FromMinutes(10));

        await Fail(Email);                         // only 4 failures fall within the last 15 minutes

        _limiter.IsBlocked(Email).Should().BeFalse();
    }

    [Fact]
    public async Task EmailWithoutAnAccount_IsLimitedTheSameWay()
    {
        await FailTimes("nobody@example.com", 5);

        var act = () => _service.LoginAsync(new LoginCommand("nobody@example.com", Password));

        await act.Should().ThrowAsync<TooManyAttemptsException>();
    }

    [Fact]
    public async Task InactiveAccount_CountsAsAFailure()
    {
        for (var i = 0; i < 5; i++)
        {
            var act = () => _service.LoginAsync(new LoginCommand("inactive@example.com", Password));
            await act.Should().ThrowAsync<UnauthorizedDomainException>();
        }

        _limiter.IsBlocked("inactive@example.com").Should().BeTrue();
    }

    [Fact]
    public async Task SuccessResetsTheCount()
    {
        await FailTimes(Email, 4);
        await _service.LoginAsync(new LoginCommand(Email, Password));

        await Fail(Email);

        _limiter.IsBlocked(Email).Should().BeFalse();
    }

    [Fact]
    public async Task OtherEmailsAreUnaffected()
    {
        await FailTimes(Email, 5);

        var user = await _service.LoginAsync(new LoginCommand("other@example.com", Password));

        user.Email.Should().Be("other@example.com");
    }

    private void AddUser(string email, bool isActive = true) =>
        _db.Users.Add(new User
        {
            Id = Guid.NewGuid(),
            Email = email,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(Password, workFactor: 4),
            IsActive = isActive,
        });

    private async Task FailTimes(string email, int times)
    {
        for (var i = 0; i < times; i++) await Fail(email);
    }

    private async Task Fail(string email)
    {
        var act = () => _service.LoginAsync(new LoginCommand(email, "wrong-password"));
        await act.Should().ThrowAsync<UnauthorizedDomainException>();
    }

    private async Task FailBlocked(string email)
    {
        var act = () => _service.LoginAsync(new LoginCommand(email, "wrong-password"));
        await act.Should().ThrowAsync<TooManyAttemptsException>();
    }

    // Spec observability, "Sign-in and registration are logged" (change add-application-logging, task 2.1).

    private IReadOnlyList<FakeLogRecord> Logged(string eventName) =>
        _logs.GetSnapshot().Where(r => r.Id.Name == eventName).ToList();

    [Fact]
    public async Task WrongPassword_IsLoggedWithTheReasonAccountIdAndMaskedEmail_NeverThePassword()
    {
        var wrong = "Wr0ng-pass-7c1e";
        var act = () => _service.LoginAsync(new LoginCommand(Email, wrong));
        await act.Should().ThrowAsync<UnauthorizedDomainException>();

        var refused = Logged("SignInRefused").Should().ContainSingle().Subject;
        refused.Level.Should().Be(LogLevel.Warning);
        refused.GetStructuredStateValue("Reason").Should().Be("WrongPassword");
        refused.GetStructuredStateValue("MaskedEmail").Should().Be("us***@example.com");
        refused.GetStructuredStateValue("UserId").Should().Be(_db.Users.Single(u => u.Email == Email).Id.ToString());
        _logs.GetSnapshot().Should().NotContain(r => r.Message.Contains(wrong) || r.Message.Contains(Email));
    }

    [Fact]
    public async Task UnknownAccount_IsLoggedWithTheMaskedEmail_AndNoAccountId()
    {
        var act = () => _service.LoginAsync(new LoginCommand("nobody@example.com", Password));
        await act.Should().ThrowAsync<UnauthorizedDomainException>();

        var refused = Logged("SignInRefused").Should().ContainSingle().Subject;
        refused.GetStructuredStateValue("Reason").Should().Be("UnknownAccount");
        refused.GetStructuredStateValue("MaskedEmail").Should().Be("no***@example.com");
        refused.GetStructuredStateValue("UserId").Should().BeNullOrEmpty();
    }

    [Fact]
    public async Task APasswordTypedIntoTheEmailField_IsLoggedAsNotAnEmail()
    {
        var act = () => _service.LoginAsync(new LoginCommand("Typed1nto-Ema1l-field", Password));
        await act.Should().ThrowAsync<Exception>();

        var refused = Logged("SignInRefused").Should().ContainSingle().Subject;
        refused.GetStructuredStateValue("MaskedEmail").Should().Be(EmailMasker.NotAnEmail);
        _logs.GetSnapshot().Should().NotContain(r => r.Message.Contains("Ty") && r.Message.Contains("Ema1l"));
    }

    [Fact]
    public async Task ThrottlingStart_AndEachAttemptItRefuses_AreLogged()
    {
        await FailTimes(Email, 5);

        var started = Logged("SignInThrottlingStarted").Should().ContainSingle().Subject;
        started.Level.Should().Be(LogLevel.Warning);
        started.GetStructuredStateValue("MaskedEmail").Should().Be("us***@example.com");

        var act = () => _service.LoginAsync(new LoginCommand(Email, Password));
        await act.Should().ThrowAsync<TooManyAttemptsException>();
        Logged("SignInRefused").Should().Contain(r => r.GetStructuredStateValue("Reason") == "Throttled");
    }

    [Fact]
    public async Task SuccessfulSignIn_IsLoggedWithTheAccountId()
    {
        var user = await _service.LoginAsync(new LoginCommand(Email, Password));

        var signedIn = Logged("UserSignedIn").Should().ContainSingle().Subject;
        signedIn.Level.Should().Be(LogLevel.Information);
        signedIn.GetStructuredStateValue("UserId").Should().Be(user.Id.ToString());
    }
}
