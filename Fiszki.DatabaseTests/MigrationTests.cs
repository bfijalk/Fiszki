using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Fiszki.DatabaseTests;

/// <summary>The schema comes from the migrations and from the idempotent script alike (design D4).</summary>
[Collection(SqlServerCollection.Name)]
public class MigrationTests(SqlServerFixture sql)
{
    private const int ModelTables = 7; // users, flashcards, learning_progress and the four OpenIddict tables

    [Fact]
    public async Task Migrations_CreateTheWholeSchema_OnAnEmptyDatabase()
    {
        var name = await sql.CreateEmptyDatabaseAsync();
        await using var db = sql.CreateContext(name);

        await db.Database.MigrateAsync();

        (await db.Database.GetPendingMigrationsAsync()).Should().BeEmpty();
        db.Database.HasPendingModelChanges().Should().BeFalse("the migrations match the model");
        (await sql.ScalarAsync(name, "SELECT COUNT(*) FROM sys.tables WHERE name <> '__EFMigrationsHistory'"))
            .Should().Be(ModelTables);
    }

    [Fact]
    public async Task IdempotentScript_RunsTwiceOnAnEmptyDatabase_AndRecordsEveryMigrationOnce()
    {
        var script = await File.ReadAllTextAsync(NewestScript());
        var name = await sql.CreateEmptyDatabaseAsync();
        await using var db = sql.CreateContext(name);
        var migrations = db.Database.GetMigrations().ToList();
        script.Should().Contain(migrations.Last(), "the script is generated from every migration");

        await sql.ExecuteScriptAsync(name, script);
        await sql.ExecuteScriptAsync(name, script);

        (await sql.ScalarAsync(name, "SELECT COUNT(*) FROM __EFMigrationsHistory")).Should().Be(migrations.Count);
        (await sql.ScalarAsync(name, "SELECT COUNT(*) FROM sys.tables WHERE name <> '__EFMigrationsHistory'"))
            .Should().Be(ModelTables);
        (await db.Database.GetPendingMigrationsAsync()).Should().BeEmpty("the script and the migrations agree");
    }

    private static string NewestScript() =>
        Directory.GetFiles(Path.Combine(SqlServerFixture.RepositoryRoot, "docs", "migrations"), "*.sql")
            .OrderBy(Path.GetFileName, StringComparer.Ordinal)
            .Last();
}
