using FluentAssertions;
using Fiszki.Services.Commands;
using Fiszki.Services.Exceptions;
using Fiszki.Services.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Fiszki.DatabaseTests;

/// <summary>Spec user-registration, "One account per email address, whatever its letter case" (design D2).</summary>
[Collection(SqlServerCollection.Name)]
public class EmailUniquenessTests(SqlServerFixture sql)
{
    private const string Password = "secret123";

    [Fact]
    public async Task RegisteringTheSameAddressInOtherLetterCase_IsRefused()
    {
        var unique = Guid.NewGuid().ToString("N");
        await using (var db = sql.CreateContext())
        {
            await TestData.UserService(db).RegisterAsync(new RegisterUserCommand($"anna.nowak.{unique}@example.com", Password));
        }

        await using (var db = sql.CreateContext())
        {
            var again = () => TestData.UserService(db).RegisterAsync(
                new RegisterUserCommand($"Anna.Nowak.{unique}@Example.com", Password));
            (await again.Should().ThrowAsync<ConflictException>())
                .WithMessage("An account with this email address already exists.");
        }

        await using var read = sql.CreateContext();
        (await read.Users.CountAsync(u => u.Email.Contains(unique))).Should().Be(1);
    }

    [Fact]
    public async Task NewAddress_KeepsTheLetterCaseItWasRegisteredWith()
    {
        var email = $"Anna.Nowak.{Guid.NewGuid():N}@Example.com";
        await using (var db = sql.CreateContext())
        {
            await TestData.UserService(db).RegisterAsync(new RegisterUserCommand(email, Password));
        }

        await using var read = sql.CreateContext();
        (await read.Users.SingleAsync(u => u.Email == email)).Email.Should().Be(email);
    }

    [Fact]
    public async Task UniqueIndex_RefusesAnAddressThatDiffersOnlyInLetterCase()
    {
        var unique = Guid.NewGuid().ToString("N");
        await using (var db = sql.CreateContext())
        {
            TestData.AddUser(db, $"case.{unique}@example.com");
            await db.SaveChangesAsync();
        }

        await using (var db = sql.CreateContext())
        {
            // Straight to the database, past the service's own check: the column's collation decides.
            TestData.AddUser(db, $"CASE.{unique}@EXAMPLE.COM");
            var save = () => db.SaveChangesAsync();
            await save.Should().ThrowAsync<DbUpdateException>();
        }
    }

    [Fact]
    public async Task SignIn_FindsTheAccountWhateverTheLetterCase()
    {
        var unique = Guid.NewGuid().ToString("N");
        await using (var db = sql.CreateContext())
        {
            await TestData.UserService(db).RegisterAsync(new RegisterUserCommand($"Login.{unique}@Example.com", Password));
        }

        await using var read = sql.CreateContext();
        var user = await TestData.UserService(read).LoginAsync(new LoginCommand($"login.{unique}@example.com", Password));
        user.Should().NotBeNull();
    }
}
