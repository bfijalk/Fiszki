using FluentAssertions;
using Fiszki.Database.Entities;
using Fiszki.Services.Commands;
using Fiszki.Services.Exceptions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Fiszki.DatabaseTests;

/// <summary>Dates come back as UTC from SQL Server, and tags keep their order (design D2 and D3).</summary>
[Collection(SqlServerCollection.Name)]
public class DateAndTagTests(SqlServerFixture sql)
{
    [Fact]
    public async Task Dates_AreReadBackAsUtc_WithTheSameValue()
    {
        var created = new DateTime(2026, 12, 23, 10, 30, 15, DateTimeKind.Utc).AddTicks(1234567);
        User user;
        Flashcard card;
        await using (var db = sql.CreateContext())
        {
            user = TestData.AddUser(db, createdAt: created);
            card = TestData.AddCard(db, user, created, archivedAt: created.AddDays(1));
            await db.SaveChangesAsync();
        }

        await using var read = sql.CreateContext();
        var storedUser = await read.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id);
        var storedCard = await read.Flashcards.AsNoTracking().SingleAsync(f => f.Id == card.Id);

        storedUser.CreatedAt.Kind.Should().Be(DateTimeKind.Utc);
        storedUser.CreatedAt.Ticks.Should().Be(created.Ticks, "datetime2 keeps every tick");
        storedCard.CreatedAt.Kind.Should().Be(DateTimeKind.Utc);
        storedCard.ArchivedAt!.Value.Kind.Should().Be(DateTimeKind.Utc);
        storedCard.ArchivedAt.Value.Should().Be(created.AddDays(1));
    }

    [Fact]
    public async Task EditConflictCheck_AcceptsTheDateReadFromTheDatabase_AndRefusesAnother()
    {
        User user;
        await using (var db = sql.CreateContext())
        {
            user = TestData.AddUser(db);
            await db.SaveChangesAsync();
        }
        Guid id;
        await using (var db = sql.CreateContext())
        {
            id = (await TestData.FlashcardService(db).CreateAsync(user.Id, new CreateFlashcardCommand("Q", "A", null))).Id;
        }

        DateTime readUpdatedAt;
        await using (var db = sql.CreateContext())
        {
            readUpdatedAt = (await TestData.FlashcardService(db).GetAsync(user.Id, id))!.UpdatedAt;
        }

        await using (var db = sql.CreateContext())
        {
            var stale = () => TestData.FlashcardService(db).UpdateAsync(user.Id,
                new UpdateFlashcardCommand(id, "Q2", "A2", null, readUpdatedAt.AddSeconds(-1)));
            await stale.Should().ThrowAsync<ConflictException>();
        }

        await using (var db = sql.CreateContext())
        {
            var updated = await TestData.FlashcardService(db).UpdateAsync(user.Id,
                new UpdateFlashcardCommand(id, "Q2", "A2", null, readUpdatedAt));
            updated.FrontContent.Should().Be("Q2");
        }
    }

    [Fact]
    public async Task Tags_ComeBackInTheirOrder()
    {
        User user;
        await using (var db = sql.CreateContext())
        {
            user = TestData.AddUser(db);
            await db.SaveChangesAsync();
        }
        Guid id;
        await using (var db = sql.CreateContext())
        {
            id = (await TestData.FlashcardService(db).CreateAsync(user.Id,
                new CreateFlashcardCommand("Q", "A", ["zeta", "alpha", "żółw"]))).Id;
        }

        await using var read = sql.CreateContext();
        (await read.Flashcards.AsNoTracking().SingleAsync(f => f.Id == id)).Tags.Should().Equal("zeta", "alpha", "żółw");
    }
}
