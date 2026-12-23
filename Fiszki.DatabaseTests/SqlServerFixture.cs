using System.Text.RegularExpressions;
using Fiszki.Database;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Testcontainers.MsSql;
using Xunit;

namespace Fiszki.DatabaseTests;

/// <summary>
/// One SQL Server container per test run, from the image of <c>database/compose.yaml</c>, so local development, these
/// tests and CI use the same engine (change move-database-to-azure-sql, design D7). The shared database gets its
/// schema from the migrations, so every run also applies them.
/// </summary>
public sealed partial class SqlServerFixture : IAsyncLifetime
{
    public const string SharedDatabase = "fiszki_tests";

    private MsSqlContainer? _container;

    /// <summary>The repository root, found from the test assembly's folder.</summary>
    public static string RepositoryRoot { get; } = FindRepositoryRoot();

    /// <summary>The image of the local server, read from <c>database/compose.yaml</c>.</summary>
    public static string Image { get; } = ReadComposeImage();

    public async Task InitializeAsync()
    {
        _container = new MsSqlBuilder(Image).Build();
        await _container.StartAsync();
        await using var db = CreateContext();
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    public string ConnectionString(string database) =>
        new SqlConnectionStringBuilder(_container!.GetConnectionString()) { InitialCatalog = database }.ConnectionString;

    /// <summary>A context on <paramref name="database"/> with the retries the applications use (design D1).</summary>
    public FiszkiDbContext CreateContext(string database = SharedDatabase) =>
        new(Options(database));

    public DbContextOptions<FiszkiDbContext> Options(string database = SharedDatabase) =>
        new DbContextOptionsBuilder<FiszkiDbContext>()
            .UseSqlServer(ConnectionString(database), sql => sql.EnableRetryOnFailure())
            .Options;

    /// <summary>A new empty database; its name is returned.</summary>
    public async Task<string> CreateEmptyDatabaseAsync()
    {
        var name = "fiszki_" + Guid.NewGuid().ToString("N");
        await using var connection = new SqlConnection(ConnectionString("master"));
        await connection.OpenAsync();
        await using var command = new SqlCommand($"CREATE DATABASE [{name}]", connection);
        await command.ExecuteNonQueryAsync();
        return name;
    }

    /// <summary>A new database with the schema of the migrations, for tests that need it to themselves.</summary>
    public async Task<string> CreateMigratedDatabaseAsync()
    {
        var name = await CreateEmptyDatabaseAsync();
        await using var db = CreateContext(name);
        await db.Database.MigrateAsync();
        return name;
    }

    /// <summary>Runs a script with <c>GO</c> batch separators, as <c>sqlcmd</c> or a query editor would.</summary>
    public async Task ExecuteScriptAsync(string database, string script)
    {
        await using var connection = new SqlConnection(ConnectionString(database));
        await connection.OpenAsync();
        foreach (var batch in BatchSeparator().Split(script).Where(b => !string.IsNullOrWhiteSpace(b)))
        {
            await using var command = new SqlCommand(batch, connection);
            await command.ExecuteNonQueryAsync();
        }
    }

    public async Task<int> ScalarAsync(string database, string sql)
    {
        await using var connection = new SqlConnection(ConnectionString(database));
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static string FindRepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Fiszki.sln")))
            {
                return dir.FullName;
            }
        }
        throw new InvalidOperationException("The repository root (Fiszki.sln) was not found above " + AppContext.BaseDirectory);
    }

    private static string ReadComposeImage()
    {
        var compose = File.ReadAllText(Path.Combine(RepositoryRoot, "database", "compose.yaml"));
        var match = ComposeImage().Match(compose);
        return match.Success
            ? match.Groups[1].Value
            : throw new InvalidOperationException("database/compose.yaml names no image");
    }

    [GeneratedRegex(@"^\s*image:\s*(\S+)\s*$", RegexOptions.Multiline)]
    private static partial Regex ComposeImage();

    [GeneratedRegex(@"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex BatchSeparator();
}

[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "SQL Server";
}
