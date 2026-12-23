using FluentAssertions;
using Fiszki.Database;
using Fiszki.Database.Entities;
using Fiszki.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Fiszki.Tests.Persistence;

/// <summary>
/// Every date comes back from the database as UTC (change move-database-to-azure-sql, design D3). The database tests
/// check the same against SQL Server; these run on the in-memory provider, which applies the same converter.
/// </summary>
public class UtcDateTimeConventionTests
{
    [Fact]
    public void EveryDateProperty_OfTheModel_UsesTheUtcConverter()
    {
        using var db = TestDbContextFactory.CreateInMemoryContext();

        var dateProperties = db.Model.GetEntityTypes()
            .SelectMany(t => t.GetProperties())
            .Where(p => p.ClrType == typeof(DateTime) || p.ClrType == typeof(DateTime?))
            .ToList();

        dateProperties.Should().NotBeEmpty();
        dateProperties.Should().OnlyContain(p => p.GetValueConverter() is UtcDateTimeConverter,
            "flashcard, user, learning progress and OpenIddict dates all come back as UTC");
    }

    [Fact]
    public async Task DateOfUnspecifiedKind_IsReadBackAsUtc_WithTheSameTicks()
    {
        var databaseName = Guid.NewGuid().ToString();
        var unspecified = new DateTime(2026, 12, 23, 10, 30, 15, DateTimeKind.Unspecified).AddTicks(1234567);
        var userId = Guid.NewGuid();
        var flashcardId = Guid.NewGuid();

        await using (var db = TestDbContextFactory.CreateInMemoryContext(databaseName))
        {
            db.Users.Add(new User { Id = userId, Email = "utc@example.com", PasswordHash = "x", CreatedAt = unspecified, UpdatedAt = unspecified });
            db.Flashcards.Add(new Flashcard
            {
                Id = flashcardId,
                UserId = userId,
                FrontContent = "Q",
                BackContent = "A",
                CreatedAt = unspecified,
                UpdatedAt = unspecified,
                ArchivedAt = unspecified,
            });
            await db.SaveChangesAsync();
        }

        await using (var db = TestDbContextFactory.CreateInMemoryContext(databaseName))
        {
            var card = await db.Flashcards.AsNoTracking().SingleAsync(f => f.Id == flashcardId);
            var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == userId);

            card.CreatedAt.Kind.Should().Be(DateTimeKind.Utc);
            card.CreatedAt.Ticks.Should().Be(unspecified.Ticks);
            card.ArchivedAt!.Value.Kind.Should().Be(DateTimeKind.Utc);
            card.ArchivedAt.Value.Ticks.Should().Be(unspecified.Ticks);
            user.CreatedAt.Kind.Should().Be(DateTimeKind.Utc);
            user.CreatedAt.Ticks.Should().Be(unspecified.Ticks);
        }
    }

    [Fact]
    public async Task LocalDate_IsStoredAsUtc()
    {
        var databaseName = Guid.NewGuid().ToString();
        var local = new DateTime(2026, 7, 1, 12, 0, 0, DateTimeKind.Local);
        var userId = Guid.NewGuid();

        await using (var db = TestDbContextFactory.CreateInMemoryContext(databaseName))
        {
            db.Users.Add(new User { Id = userId, Email = "local@example.com", PasswordHash = "x", CreatedAt = local, UpdatedAt = local });
            await db.SaveChangesAsync();
        }

        await using (var db = TestDbContextFactory.CreateInMemoryContext(databaseName))
        {
            var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == userId);
            user.CreatedAt.Should().Be(local.ToUniversalTime());
            user.CreatedAt.Kind.Should().Be(DateTimeKind.Utc);
        }
    }
}
