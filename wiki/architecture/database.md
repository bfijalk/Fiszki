---
title: Database, schema and migrations
type: architecture
summary: Where Fiszki keeps its data (Azure SQL Database when deployed, SQL Server in a container locally and in the database tests, the in-memory provider in test mode), how both applications connect with retries, the model conventions SQL Server needs (UTC dates, case-insensitive email collation, tags as JSON, one cascade path), the single migration and its idempotent script applied by hand, the database check after the start, and what the database tests cover.
tags: [database, sql-server, azure-sql, azure-sql-database, ef-core, entity-framework, provider, connection-string, retries, transient-errors, schema, migrations, initial-create, idempotent-script, sqlcmd, quoted-identifier, collation, case-insensitive, utc, datetime, tags-json, cascade, startup-check, database-reachable, docker, compose, local-database, testcontainers, database-tests, in-memory, test-mode, postgresql, npgsql, history]
sources:
  - Program.cs
  - Fiszki.McpServer/Program.cs
  - Fiszki.Database/FiszkiDbContext.cs
  - Fiszki.Database/UtcDateTimeConverter.cs
  - Fiszki.Database/Configurations/UserConfiguration.cs
  - Fiszki.Database/Configurations/FlashcardConfiguration.cs
  - Fiszki.Database/Configurations/LearningProgressConfiguration.cs
  - Fiszki.Database/DesignTime/FiszkiDbContextFactory.cs
  - Fiszki.Database/Migrations/20261223132210_InitialCreate.cs
  - Fiszki.Database/Fiszki.Database.csproj
  - docs/migrations/20261223132210_InitialCreate.sql
  - Fiszki.Services/Hosting/DatabaseStartupCheck.cs
  - Fiszki.Services/Hosting/StartupLog.cs
  - OAuth/PreRegisteredClientsSeeder.cs
  - OAuth/Setup/OAuthServerSetup.cs
  - database/compose.yaml
  - appsettings.json
  - appsettings.Development.json
  - Fiszki.McpServer/appsettings.Development.json
  - Fiszki.DatabaseTests/SqlServerFixture.cs
  - Fiszki.DatabaseTests/MigrationTests.cs
  - Fiszki.DatabaseTests/LeaderboardQueryTests.cs
  - Fiszki.DatabaseTests/FlashcardQueryTests.cs
  - Fiszki.DatabaseTests/EmailUniquenessTests.cs
  - Fiszki.DatabaseTests/DateAndTagTests.cs
  - Fiszki.DatabaseTests/OpenIddictStoreTests.cs
  - Fiszki.Tests/Services/DatabaseStartupCheckTests.cs
  - Fiszki.Tests/Persistence/UtcDateTimeConventionTests.cs
  - .github/workflows/ci-cd.yml
  - openspec/specs/observability/spec.md
  - openspec/specs/ci-cd-pipeline/spec.md
  - openspec/specs/user-registration/spec.md
  - README.md
verified_commit: 859cc487957c2cc27606ce0b341d90bef811a48e
confidence: high
---

# Database, schema and migrations

## Responsibility

Where the data of both applications lives, how the schema is created and changed, how the applications connect,
what they do while the database is slow to answer, and what is tested against the real database engine. The
tables themselves are on the data-model pages: [[user-entity]], [[flashcard-entity]] and
[[learning-progress-entity]].

| Where | Database |
|---|---|
| Deployed website and MCP server | Azure SQL Database (the README and the About Technicalities page; how it is set up is not part of this wiki) |
| Local development | SQL Server in a container, started with `database/compose.yaml` |
| Database tests (`Fiszki.DatabaseTests`), locally and in CI | SQL Server in a container the tests start themselves, from the same image |
| Test mode (browser tests), unit and integration tests | The EF Core in-memory provider |

Until change `move-database-to-azure-sql` (archived 2026-12-23) the applications used PostgreSQL through Npgsql,
with a `citext` email column, `text[]` tags and five migrations. Those migrations and their scripts are only in
the git history now.

## Structure

- **Provider.** Outside test mode both hosts register `FiszkiDbContext` with
  `UseSqlServer(..., sql => sql.EnableRetryOnFailure())` and the connection string `FiszkiDatabase` (`Program.cs`;
  `Fiszki.McpServer/Program.cs`). The retries (EF Core's default retrying strategy) cover transient errors and a
  database that takes a while to accept its first connection. In test mode the website uses
  `UseInMemoryDatabase("FiszkiTestDb")`, and the MCP server does the same in the Test environment.
- **Model conventions** (`Fiszki.Database/FiszkiDbContext.cs` `ConfigureConventions`). Every `DateTime` and
  `DateTime?` property, OpenIddict's included, uses `Fiszki.Database/UtcDateTimeConverter.cs`
  `UtcDateTimeConverter`. It stores UTC, converting a local time and taking an unspecified one as UTC, and reads
  every value back with `Kind=Utc`. SQL Server returns `datetime2` with an unspecified kind. Without the converter,
  the dates in the MCP tool's JSON would lose their `Z`, and `ToUniversalTime()` in the edit conflict check of
  `Fiszki.Services/Services/FlashcardService.cs` `UpdateAsync` would shift them by the machine's time zone.
- **Email column** (`Fiszki.Database/Configurations/UserConfiguration.cs` `EmailMaxLength`, `EmailCollation`).
  It is 255 characters long, the registration limit, because SQL Server cannot index `nvarchar(max)`. It has the
  explicit case-insensitive collation `SQL_Latin1_General_CP1_CI_AS`, so its unique index treats two addresses
  that differ only in letter case as the same, whatever collation the database was created with
  (`openspec/specs/user-registration/spec.md`, requirement
  "One account per email address, whatever its letter case").
- **Tags** stay `List<string>` (`Fiszki.Database/Configurations/FlashcardConfiguration.cs` `Configure`). The SQL
  Server provider stores a primitive collection as a JSON list in one `nvarchar(max)` column. No query filters on
  tags.
- **Cascades** (`Fiszki.Database/Configurations/LearningProgressConfiguration.cs` `Configure`). SQL Server refuses
  two cascade paths to one table (error 1785), and `learning_progress` had two from `users`: directly, and through
  `flashcards`. The database keeps the cascade through `flashcards`, which deleting a flashcard needs. The direct
  foreign key to `users` is `ClientCascade`: EF deletes the tracked entries, and the database uses `NO ACTION`.
  The application never deletes users. A user deleted by hand in the database still loses their progress, through
  their flashcards (`Fiszki.DatabaseTests/FlashcardQueryTests.cs`
  `DeletingAUserInTheDatabase_DeletesTheirFlashcardsAndProgress`).
- **Migrations.** There is one migration, `Fiszki.Database/Migrations/20261223132210_InitialCreate.cs`
  `InitialCreate`, which creates the seven tables (users, flashcards, learning_progress and the four OpenIddict
  tables). `docs/migrations/20261223132210_InitialCreate.sql` is its idempotent script, made with
  `dotnet ef migrations script --idempotent` and named after the newest migration. After a new migration the
  script is generated again and the old one removed (README, "Database Migrations"). The design-time factory
  `Fiszki.Database/DesignTime/FiszkiDbContextFactory.cs` `FiszkiDbContextFactory` uses `FISZKI_MIGRATION_CS` when
  it is set, and otherwise `LocalConnectionString`, the local server.
- **Database check after the start** (`Fiszki.Services/Hosting/DatabaseStartupCheck.cs` `DatabaseStartupCheck`,
  registered by both hosts outside test mode with `AddDatabaseStartupCheck`):
  - It waits for `ApplicationStarted`, so the server is already listening.
  - It then calls `CanConnectAsync` through an `IDatabaseProbe`, retrying with a delay of 1 second that doubles up
    to 15 seconds, for up to 2 minutes (`DatabaseStartupCheckOptions`). An attempt that throws counts as failed.
  - It logs `DatabaseReachable` at the first success, or one `DatabaseUnreachable` at Error when the time is up
    (`Fiszki.Services/Hosting/StartupLog.cs` `StartupLog`; `openspec/specs/observability/spec.md`, requirement
    "Start does not wait for the database").
  - A failure no longer stops the website. Until 2026-12-23 both hosts checked synchronously before
    `app.Run()`, and the website stopped on an exception.
- **Pre-registered OAuth clients** (`OAuth/PreRegisteredClientsSeeder.cs` `PreRegisteredClientsSeeder`). It is a
  `BackgroundService` whose upserts wait for the start. In test mode it still runs before the start, because the
  integration tests use the test client on their first request (registered in `OAuth/Setup/OAuthServerSetup.cs`
  `AddFiszkiOAuthServer`). See [[oauth-authorization]].

## Interactions

- **Called by:** the services through `FiszkiDbContext` ([[application-layers]]), the OpenIddict stores
  ([[oauth-authorization]], [[connected-apps]]) and the MCP tools ([[mcp-server]]).
- **Traces:** database commands appear as SqlClient spans in local development, never with parameter values
  ([[local-observability]]).
- **Logs:** the startup events and the library levels are in [[application-logging]]. EF Core logs fall under the
  `Microsoft` category at Warning.
- **Pipeline:** the database tests run in the Unit Tests job ([[ci-cd-and-startup]]). Nothing applies the schema
  automatically.

## Configuration and wiring

- `ConnectionStrings:FiszkiDatabase` is empty in `appsettings.json`. For the deployed applications it is set
  outside the repository.
- Both `appsettings.Development.json` files point to the local server, `localhost,1433`, database `fiszki_dev`,
  with a password used only by that local container (`database/compose.yaml`).
- **Local server.** `docker compose -f database/compose.yaml up -d` starts SQL Server 2025
  (`mcr.microsoft.com/mssql/server:2025-latest`, `platform: linux/amd64`, port on `127.0.0.1` only, a named
  volume). Then `dotnet ef database update --project Fiszki.Database/Fiszki.Database.csproj --startup-project
  Fiszki.csproj` creates the schema. The image is amd64 only: on Apple Silicon it runs under Docker Desktop's
  Rosetta emulation (README).
- **Applying the script by hand.** The script needs `QUOTED_IDENTIFIER` on, because the OpenIddict tables have
  filtered unique indexes. `dotnet ef`, SSMS and the Azure portal's query editor have it on. `sqlcmd` has it off
  unless `-I` is given (README). `Fiszki.DatabaseTests/MigrationTests.cs`
  `IdempotentScript_RunsTwiceOnAnEmptyDatabase_AndRecordsEveryMigrationOnce` checks that the newest script runs
  twice.
- **Package pin.** `Fiszki.Database/Fiszki.Database.csproj` pins `Microsoft.Bcl.Cryptography` 10.0.16. SqlClient
  would otherwise bring 10.0.2, which has a known high severity vulnerability.

## Database tests

`Fiszki.DatabaseTests` runs against SQL Server, not the in-memory provider, because the in-memory provider shows
neither the SQL Server translation of the queries nor the collation, the cascades, the JSON tags or the UTC
conversion.

- **Fixture** (`Fiszki.DatabaseTests/SqlServerFixture.cs` `SqlServerFixture`). It starts one container per run with
  Testcontainers (`MsSqlBuilder`), using the image it reads from `database/compose.yaml`. It migrates a shared
  database, and `CreateMigratedDatabaseAsync` gives a test a database of its own. The ranking tests use one,
  because the ranking covers every active user.
- **What the tests cover:**
  - `MigrationTests`: the migration, and the script run twice;
  - `LeaderboardQueryTests`: points with archived flashcards, ties, users without flashcards, inactive users
    left out;
  - `FlashcardQueryTests`: archive, restore, delete and the cascades, and the MCP flashcards counts;
  - `EmailUniquenessTests`: one account per address whatever its letter case, through the service and the
    index, and sign-in in other letter case;
  - `DateAndTagTests`: UTC dates to the tick, the edit conflict check, tags in their order;
  - `OpenIddictStoreTests`: the retrying strategy, a pre-registered client upserted, a connected app listed and
    disconnected, a token redeemed.
- **CI.** The tests run as the step "Run database tests (SQL Server)" of the Unit Tests job, with
  `if: ${{ !cancelled() }}` and no coverage (`.github/workflows/ci-cd.yml` job `unit-tests`;
  `openspec/specs/ci-cd-pipeline/spec.md`, requirement "Build and unit tests run on every pipeline run").
  `ubuntu-latest` has Docker. They need Docker locally too. `Fiszki.Tests` does not.
- **In-memory checks of the same conventions.** `Fiszki.Tests/Persistence/UtcDateTimeConventionTests.cs` checks
  that every date property uses the converter. `Fiszki.Tests/Services/DatabaseStartupCheckTests.cs` covers the start
  check with a fake probe: a slow first connection, a database that never answers, a throwing attempt, nothing
  before the start, and a stop before the start.

## Behavior worth knowing

- **A refused connection is not transient for EF.** A stopped local container (SqlClient error 10061) fails the
  pre-registered client seeding at once. The client is then stored at the next start, which is why the README
  says to start the database before the applications. The start check retries every failure for its whole
  window.
- **The first action after a quiet period can wait** while the database accepts its first connection. The
  retries make it wait instead of fail, and the start check begins connecting as soon as an application starts.
- **Test mode does not exercise SQL Server.** The browser tests run on the in-memory provider, so everything
  specific to SQL Server is covered by the database tests alone.

## Related

- [[application-layers]]
- [[ci-cd-and-startup]]
- [[user-entity]]
- [[flashcard-entity]]
- [[learning-progress-entity]]
- [[oauth-authorization]]
- [[local-observability]]
- [[application-logging]]
