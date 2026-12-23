using FluentAssertions;
using Fiszki.Authentication;
using Fiszki.Database;
using Fiszki.Database.Entities;
using Fiszki.Services.Commands;
using Fiszki.Services.Services;
using Fiszki.Services.Validation;
using Fiszki.Tests.Helpers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Xunit;

namespace Fiszki.Tests.Services;

/// <summary>
/// Spec observability, "Sign-in and registration are logged", scenario "Successful sign-in and sign-out" (change
/// add-application-logging, task 2.2): the sign-in is logged by the user service, the sign-out by the circuit's
/// session, both with the same account id and never the address.
/// </summary>
public class SignOutLoggingTests : IDisposable
{
    private const string Email = "kasia.zielinska@example.com";
    private const string Password = "Secret123";

    private readonly FiszkiDbContext _db = TestDbContextFactory.CreateInMemoryContext();
    private readonly FakeLogCollector _logs = new();

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task SignInThenSignOut_AreLoggedWithTheSameAccountId()
    {
        _db.Users.Add(new User
        {
            Id = Guid.NewGuid(),
            Email = Email,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(Password, workFactor: 4),
            IsActive = true,
        });
        await _db.SaveChangesAsync();
        var clock = new ManualTimeProvider();
        var users = new UserService(_db, new RegisterUserCommandValidator(), new LoginCommandValidator(),
            new LoginAttemptLimiter(clock, new FakeLogger<LoginAttemptLimiter>(_logs)), new ChangePasswordCommandValidator(),
            clock, new FakeLogger<UserService>(_logs));
        var session = new CustomAuthStateProvider(new FakeLogger<CustomAuthStateProvider>(_logs));

        var user = await users.LoginAsync(new LoginCommand(Email, Password));
        session.MarkUserAsAuthenticated(user);
        session.MarkUserAsLoggedOut();

        var events = _logs.GetSnapshot().Select(r => (r.Id.Name, r.Level, UserId: r.GetStructuredStateValue("UserId"))).ToList();
        events.Should().Equal(
            ("UserSignedIn", LogLevel.Information, user.Id.ToString()),
            ("UserSignedOut", LogLevel.Information, user.Id.ToString()));
        _logs.GetSnapshot().Should().NotContain(r => r.Message.Contains(Email));
    }

    [Fact]
    public void SigningOutWithoutAUser_LogsNothing()
    {
        var session = new CustomAuthStateProvider(new FakeLogger<CustomAuthStateProvider>(_logs));

        session.MarkUserAsLoggedOut();

        _logs.GetSnapshot().Should().BeEmpty();
    }
}
