using FluentAssertions;
using Fiszki.Database.Entities;
using Fiszki.Services.Services;
using Xunit;

namespace Fiszki.DatabaseTests;

/// <summary>
/// The ranking query on SQL Server (spec leaderboard). It ranks every active user, so each test gets a database of
/// its own.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class LeaderboardQueryTests(SqlServerFixture sql) : IAsyncLifetime
{
    private string _database = string.Empty;

    public async Task InitializeAsync() => _database = await sql.CreateMigratedDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Points_CountArchivedFlashcards_AndEqualPointsGoToWhoReachedThemFirst()
    {
        User first, second, third;
        await using (var db = sql.CreateContext(_database))
        {
            // 2 flashcards, 1 of them archived: 2 + 3 = 5 points, reached when the second one was archived.
            first = TestData.AddUser(db, "first@example.com");
            TestData.AddCard(db, first, TestData.Start.AddHours(1));
            TestData.AddCard(db, first, TestData.Start.AddHours(2), archivedAt: TestData.Start.AddHours(3));
            // 5 flashcards: 5 points, reached later, with the fifth one.
            second = TestData.AddUser(db, "second@example.com");
            for (var i = 0; i < 5; i++)
            {
                TestData.AddCard(db, second, TestData.Start.AddHours(1 + i));
            }
            third = TestData.AddUser(db, "third@example.com");
            TestData.AddCard(db, third, TestData.Start.AddHours(1), source: CreationSource.Ai);
            // Inactive users are not ranked, however many points they would have.
            var inactive = TestData.AddUser(db, "inactive@example.com", active: false);
            for (var i = 0; i < 10; i++)
            {
                TestData.AddCard(db, inactive, TestData.Start.AddMinutes(i));
            }
            await db.SaveChangesAsync();
        }

        await using var read = sql.CreateContext(_database);
        var leaderboard = new LeaderboardService(read);
        var page = await leaderboard.GetAsync(second.Id);

        page.TotalUsers.Should().Be(3);
        page.Rows.Select(r => (r.Position, r.MaskedEmail, r.Points, r.Flashcards, r.Archived)).Should().Equal(
            (1, "fi***@example.com", 5, 2, 1),
            (2, "se***@example.com", 5, 5, 0),
            (3, "th***@example.com", 1, 1, 0));
        page.Banner.Position.Should().Be(2);
        page.Banner.PointsGap.Should().Be(0);
        page.Banner.SamePointsCount.Should().Be(1);
        (await leaderboard.GetAsync(first.Id)).Banner.IsLeader.Should().BeTrue();
        (await leaderboard.GetAsync(third.Id)).Banner.Position.Should().Be(3);
    }

    [Fact]
    public async Task UsersWithoutFlashcards_AreRankedAfterThoseWithPoints_OldestAccountFirst()
    {
        User older, newer, withCard;
        await using (var db = sql.CreateContext(_database))
        {
            newer = TestData.AddUser(db, "newer@example.com", createdAt: TestData.Start.AddDays(2));
            older = TestData.AddUser(db, "older@example.com", createdAt: TestData.Start.AddDays(1));
            withCard = TestData.AddUser(db, "withcard@example.com", createdAt: TestData.Start.AddDays(3));
            TestData.AddCard(db, withCard, TestData.Start.AddDays(4));
            await db.SaveChangesAsync();
        }

        await using var read = sql.CreateContext(_database);
        var page = await new LeaderboardService(read).GetAsync(older.Id);

        page.Rows.Select(r => r.MaskedEmail).Should().Equal("wi***@example.com", "ol***@example.com", "ne***@example.com");
    }
}
