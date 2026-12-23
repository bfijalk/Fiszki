using FluentAssertions;
using Fiszki.Database.Entities;
using Fiszki.Services.Commands;
using Fiszki.Services.Models;
using Fiszki.Services.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Fiszki.DatabaseTests;

/// <summary>Archiving, restoring and deleting flashcards, and the counts of the MCP flashcards tool, on SQL Server.</summary>
[Collection(SqlServerCollection.Name)]
public class FlashcardQueryTests(SqlServerFixture sql)
{
    [Fact]
    public async Task ArchiveRestoreAndDelete_ChangeTheListsAndTheSummary()
    {
        User user;
        await using (var db = sql.CreateContext())
        {
            user = TestData.AddUser(db);
            await db.SaveChangesAsync();
        }

        var ids = new List<Guid>();
        await using (var db = sql.CreateContext())
        {
            var flashcards = TestData.FlashcardService(db);
            for (var i = 0; i < 3; i++)
            {
                ids.Add((await flashcards.CreateAsync(user.Id, new CreateFlashcardCommand($"Q{i}", $"A{i}", ["tag"]))).Id);
            }
            await flashcards.ArchiveAsync(user.Id, ids[0]);
        }

        await using (var db = sql.CreateContext())
        {
            var flashcards = TestData.FlashcardService(db);
            (await flashcards.ListAsync(user.Id)).Select(f => f.Id).Should().BeEquivalentTo([ids[1], ids[2]]);
            (await flashcards.ListAsync(user.Id, state: FlashcardListState.Archived)).Select(f => f.Id).Should().Equal(ids[0]);
            var summary = await flashcards.GetSummaryAsync(user.Id);
            (summary.Total, summary.Manual, summary.Archived).Should().Be((3, 3, 1));

            await flashcards.RestoreAsync(user.Id, ids[0]);
            (await flashcards.ListAsync(user.Id)).Should().HaveCount(3);
            (await flashcards.GetSummaryAsync(user.Id)).Archived.Should().Be(0);
        }
    }

    [Fact]
    public async Task DeletingAFlashcard_DeletesItsLearningProgress()
    {
        User user;
        Flashcard card;
        await using (var db = sql.CreateContext())
        {
            user = TestData.AddUser(db);
            card = TestData.AddCard(db, user, TestData.Start);
            db.LearningProgress.Add(new LearningProgress { Id = Guid.NewGuid(), FlashcardId = card.Id, UserId = user.Id });
            await db.SaveChangesAsync();
        }

        await using (var db = sql.CreateContext())
        {
            await TestData.FlashcardService(db).DeleteAsync(user.Id, card.Id);
        }

        await using var read = sql.CreateContext();
        (await read.Flashcards.AnyAsync(f => f.Id == card.Id)).Should().BeFalse();
        (await read.LearningProgress.AnyAsync(lp => lp.FlashcardId == card.Id))
            .Should().BeFalse("the database cascades from flashcards to learning progress (design D2)");
    }

    [Fact]
    public async Task DeletingAUserInTheDatabase_DeletesTheirFlashcardsAndProgress()
    {
        User user;
        await using (var db = sql.CreateContext())
        {
            user = TestData.AddUser(db);
            var card = TestData.AddCard(db, user, TestData.Start);
            db.LearningProgress.Add(new LearningProgress { Id = Guid.NewGuid(), FlashcardId = card.Id, UserId = user.Id });
            await db.SaveChangesAsync();
        }

        await using (var db = sql.CreateContext())
        {
            // As an operator would by hand: straight in the database, not through tracked entities.
            await db.Users.Where(u => u.Id == user.Id).ExecuteDeleteAsync();
        }

        await using var read = sql.CreateContext();
        (await read.Flashcards.AnyAsync(f => f.UserId == user.Id)).Should().BeFalse();
        (await read.LearningProgress.AnyAsync(lp => lp.UserId == user.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task McpFlashcardsTool_CountsAllActiveAndArchived_NewestFirst()
    {
        User user;
        await using (var db = sql.CreateContext())
        {
            user = TestData.AddUser(db);
            TestData.AddCard(db, user, TestData.Start.AddHours(1), source: CreationSource.Ai);
            TestData.AddCard(db, user, TestData.Start.AddHours(2), source: CreationSource.Ai);
            TestData.AddCard(db, user, TestData.Start.AddHours(3), archivedAt: TestData.Start.AddHours(4));
            await db.SaveChangesAsync();
        }

        await using var read = sql.CreateContext();
        var result = await new UserFlashcardsService(read, NullLogger<UserFlashcardsService>.Instance)
            .GetByEmailAsync(user.Id, user.Email);

        (result.Total, result.Active, result.Archived, result.Truncated).Should().Be((3, 2, 1, false));
        result.Flashcards.Select(f => f.CreatedAt).Should().BeInDescendingOrder();
        result.Flashcards[0].ArchivedAt.Should().Be(TestData.Start.AddHours(4));
    }
}
