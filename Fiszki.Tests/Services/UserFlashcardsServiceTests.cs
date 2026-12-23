using FluentAssertions;
using Fiszki.Database;
using Fiszki.Database.Entities;
using Fiszki.Services.Exceptions;
using Fiszki.Services.Services;
using Fiszki.Tests.Helpers;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Fiszki.Tests.Services;

/// <summary>
/// The access rule and content of get_user_flashcards (spec mcp-flashcards-tool; design D6 and D9 of change
/// add-mcp-server).
/// </summary>
public class UserFlashcardsServiceTests : IDisposable
{
    private readonly FiszkiDbContext _db = TestDbContextFactory.CreateInMemoryContext();
    private readonly ListLogger<UserFlashcardsService> _log = new();
    private readonly UserFlashcardsService _service;
    private readonly DateTime _now = new(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc);

    public UserFlashcardsServiceTests() => _service = new UserFlashcardsService(_db, _log);

    public void Dispose() => _db.Dispose();

    private User AddUser(string email, UserRole role = UserRole.Basic, bool isActive = true)
    {
        var user = new User { Id = Guid.NewGuid(), Email = email, PasswordHash = "x", Role = role, IsActive = isActive };
        _db.Users.Add(user);
        _db.SaveChanges();
        return user;
    }

    private Flashcard AddCard(User owner, string front, int minutesAgo, CreationSource source = CreationSource.Ai, bool archived = false)
    {
        var card = new Flashcard
        {
            Id = Guid.NewGuid(),
            UserId = owner.Id,
            FrontContent = front,
            BackContent = "answer to " + front,
            CreationSource = source,
            Tags = new List<string> { "tag" },
            CreatedAt = _now.AddMinutes(-minutesAgo),
            UpdatedAt = _now.AddMinutes(-minutesAgo),
            ArchivedAt = archived ? _now : null,
        };
        _db.Flashcards.Add(card);
        return card;
    }

    [Fact]
    public async Task OwnEmail_ReturnsTheCallersFlashcards()
    {
        var me = AddUser("me@example.com");
        AddCard(me, "a", 3); AddCard(me, "b", 2); AddCard(me, "c", 1);
        AddCard(AddUser("other@example.com"), "not mine", 1);
        await _db.SaveChangesAsync();

        var result = await _service.GetByEmailAsync(me.Id, "me@example.com");

        result.Email.Should().Be("me@example.com");
        result.Flashcards.Select(f => f.FrontContent).Should().Equal("c", "b", "a");
    }

    [Fact]
    public async Task OwnEmail_WithoutFlashcards_IsAnEmptyListNotAnError()
    {
        var me = AddUser("empty@example.com");

        var result = await _service.GetByEmailAsync(me.Id, "empty@example.com");

        result.Flashcards.Should().BeEmpty();
        result.Total.Should().Be(0);
        result.Truncated.Should().BeFalse();
    }

    [Fact]
    public async Task LetterCaseIsIgnored()
    {
        var me = AddUser("Jan.Kowalski@example.com");
        AddCard(me, "q", 1);
        await _db.SaveChangesAsync();

        var result = await _service.GetByEmailAsync(me.Id, "  jan.kowalski@EXAMPLE.com ");

        result.Total.Should().Be(1);
        result.Email.Should().Be("Jan.Kowalski@example.com");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task NoEmail_ReturnsTheCallersOwnFlashcards_WithoutAnAuditEntry(string? email)
    {
        // An administrator, so a read of someone else's flashcards would show in the audit log.
        var me = AddUser("me@example.com", UserRole.Admin);
        AddCard(me, "a", 2); AddCard(me, "b", 1);
        AddCard(AddUser("other@example.com"), "not mine", 1);
        await _db.SaveChangesAsync();

        var result = await _service.GetByEmailAsync(me.Id, email);

        result.Email.Should().Be("me@example.com");
        result.Flashcards.Select(f => f.FrontContent).Should().Equal("b", "a");
        _log.Messages.Should().BeEmpty();
    }

    [Fact]
    public async Task NoEmail_ForACallerWhoIsNoLongerAUser_IsNotFound()
    {
        var act = () => _service.GetByEmailAsync(Guid.NewGuid(), null);

        (await act.Should().ThrowAsync<DomainNotFoundException>()).WithMessage("No user with this email was found.");
    }

    [Fact]
    public async Task Administrator_ReadsAnotherUser_EvenAnInactiveOne_AndIsAudited()
    {
        var admin = AddUser("admin@example.com", UserRole.Admin);
        var other = AddUser("student@example.com", isActive: false);
        for (var i = 0; i < 5; i++) AddCard(other, "secret question " + i, i);
        await _db.SaveChangesAsync();

        var result = await _service.GetByEmailAsync(admin.Id, "student@example.com");

        result.Total.Should().Be(5);
        var entry = _log.Messages.Should().ContainSingle().Subject;
        entry.Should().Contain(admin.Id.ToString()).And.Contain(other.Id.ToString());
        entry.Should().NotContain("secret question", "the audit entry carries ids only, never content");
    }

    [Fact]
    public async Task BasicUser_ForeignEmail_GetsTheSameErrorAsAnUnknownEmail()
    {
        var me = AddUser("me@example.com");
        AddUser("other@example.com");

        var foreign = () => _service.GetByEmailAsync(me.Id, "other@example.com");
        var unknown = () => _service.GetByEmailAsync(me.Id, "nobody@example.com");

        var foreignError = (await foreign.Should().ThrowAsync<DomainNotFoundException>()).Which.Message;
        var unknownError = (await unknown.Should().ThrowAsync<DomainNotFoundException>()).Which.Message;
        foreignError.Should().Be("No user with this email was found.").And.Be(unknownError);
        // The answer is the same for both, but the logs tell them apart, with masked addresses only and no
        // administrator's read (spec observability, "MCP requests are logged", scenario "Refused lookup").
        _log.Messages.Should().HaveCount(2);
        _log.Messages[0].Should().Contain("ot***@example.com").And.Contain("NotAllowed").And.NotContain("other@example.com");
        _log.Messages[1].Should().Contain("no***@example.com").And.Contain("UnknownAccount").And.NotContain("nobody@example.com");
    }

    [Fact]
    public async Task AdministratorWhoseRoleWasRemoved_LosesAccessOnTheNextCall()
    {
        var admin = AddUser("admin@example.com", UserRole.Admin);
        AddUser("other@example.com");
        (await _service.GetByEmailAsync(admin.Id, "other@example.com")).Email.Should().Be("other@example.com");

        admin.Role = UserRole.Basic;
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        var act = () => _service.GetByEmailAsync(admin.Id, "other@example.com");
        await act.Should().ThrowAsync<DomainNotFoundException>();
    }

    [Fact]
    public async Task MixedFlashcards_AllStatesAndSources_NewestFirst_WithCounts()
    {
        var me = AddUser("me@example.com");
        AddCard(me, "oldest active ai", 30);
        AddCard(me, "archived manual", 20, CreationSource.Manual, archived: true);
        AddCard(me, "newest active ai", 10);
        await _db.SaveChangesAsync();

        var result = await _service.GetByEmailAsync(me.Id, "me@example.com");

        result.Flashcards.Select(f => f.FrontContent).Should().Equal("newest active ai", "archived manual", "oldest active ai");
        (result.Total, result.Active, result.Archived).Should().Be((3, 2, 1));
        var archived = result.Flashcards.Single(f => f.FrontContent == "archived manual");
        archived.ArchivedAt.Should().NotBeNull();
        archived.CreationSource.Should().Be("Manual");
        result.Flashcards.Where(f => f.ArchivedAt == null).Select(f => f.CreationSource).Should().OnlyContain(s => s == "Ai");
        archived.Tags.Should().Equal("tag");
    }

    [Fact]
    public async Task MoreThan1000Flashcards_ReturnsTheNewest1000_AndSaysHowManyThereAre()
    {
        var me = AddUser("busy@example.com");
        for (var i = 0; i < 1200; i++) AddCard(me, "card " + i, minutesAgo: i);
        await _db.SaveChangesAsync();

        var result = await _service.GetByEmailAsync(me.Id, "busy@example.com");

        result.Flashcards.Should().HaveCount(1000);
        result.Total.Should().Be(1200);
        result.Truncated.Should().BeTrue();
        result.Flashcards.First().FrontContent.Should().Be("card 0");
        result.Flashcards.Last().FrontContent.Should().Be("card 999");
    }

    [Fact]
    public async Task UnknownCaller_GetsTheNotFoundError()
    {
        AddUser("other@example.com");

        var act = () => _service.GetByEmailAsync(Guid.NewGuid(), "other@example.com");

        await act.Should().ThrowAsync<DomainNotFoundException>();
    }
}

/// <summary>Collects formatted log messages for assertions.</summary>
public sealed class ListLogger<T> : ILogger<T>
{
    public List<string> Messages { get; } = new();

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        Messages.Add(formatter(state, exception));
}
