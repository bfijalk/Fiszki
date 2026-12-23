# Design

## Context

See proposal.md for why. The current state that shapes the approach:

- Both hosts register `FiszkiDbContext` with `UseNpgsql` and the connection string `FiszkiDatabase`
  (`Program.cs`, `Fiszki.McpServer/Program.cs`). Test mode, the integration tests and the functional tests use the
  in-memory provider instead.
- What is specific to PostgreSQL in the model: the email column is `citext` with a unique index, the context
  enables the `citext` and `pgcrypto` extensions, flashcard tags (`List<string>`) are a `text[]` column, and
  `timestamptz` columns come back as `DateTime` values with `Kind=Utc`. No query filters on tags, and the code uses
  no PostgreSQL function and no raw SQL. Every email comparison is normalized with `ToLower`
  (`UserService`, `UserFlashcardsService`).
- The five migrations carry Npgsql types and annotations. Nothing applies migrations automatically: the schema of
  a real database is applied by hand from the scripts in `docs/migrations/`.
- At start, the website checks the database synchronously before `app.Run()` (`db.Database.CanConnect()`) and the
  MCP server does the same asynchronously; the events are `DatabaseReachable` and `DatabaseUnreachable`
  (`Fiszki.Services/Hosting/StartupLog.cs`). `PreRegisteredClientsSeeder` is an `IHostedService` whose `StartAsync`
  runs before the server listens. In the website, an exception during this part of the start stops it outside
  test mode.
- Both `TelemetrySetup` classes listen to the `Npgsql` activity source, and both `appsettings.json` files set the
  `Npgsql` category to Warning.
- The application code starts no transaction of its own. `ConnectedAppsService` revokes tokens one by one.
  OpenIddict's Entity Framework Core stores use transactions of their own.
- `FlashcardService` detects an edit conflict by comparing `UpdatedAt` values after `ToUniversalTime()`, which
  treats a `DateTime` of unspecified kind as local time.
- No automated test runs against the real database engine. The ranking and archiving queries were run once by
  hand against PostgreSQL. The PostgreSQL helpers of `Fiszki.FunctionalTests` connect to a local database and
  swallow the connection error, so in CI they do nothing.
- `Fiszki.Services` may depend on `Microsoft.Extensions.Hosting` but not on any `Microsoft.AspNetCore` namespace
  (architecture tests).

## Goals / Non-Goals

**Goals:**
- The applications behave on the new engine as they do today, which tests against that engine show on a
  developer machine and in CI.
- Local development, the database tests and CI use the same SQL Server image, so the engine version is the same
  everywhere.
- A slow first connection never blocks the start of an application.

**Non-Goals:**
- Supporting PostgreSQL and SQL Server side by side.
- Applying migrations automatically at start or in the pipeline.
- Signing in to the database without a password (managed identity). It can follow later.
- Running the functional tests against SQL Server.
- Describing how the cloud resources are set up. That stays outside the repository.

## Decisions

### D1. The SQL Server provider, with retries on transient failures

Both hosts call `UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure())`. The connection string keeps
its name `FiszkiDatabase`, so only its value changes in the settings. The default retrying strategy (up to six
retries with a growing delay) covers a first connection that takes a while, as well as the transient errors of a
cloud database. The design-time factory uses the same provider.

A retrying strategy refuses transactions that are started outside it. The application code starts none, but
OpenIddict does, so the database tests run the OpenIddict paths (D7) with retries switched on. If one fails, that
operation is wrapped in `Database.CreateExecutionStrategy().ExecuteAsync(...)`.

- Alternative: no retries. Rejected: the first action after a quiet period would fail instead of waiting.

### D2. The model without PostgreSQL types

- The `HasPostgresExtension` calls are removed.
- The email column gets `HasMaxLength(255)`, the limit of the registration validator, because SQL Server cannot
  index `nvarchar(max)`. It also gets an explicit case-insensitive collation (`SQL_Latin1_General_CP1_CI_AS`)
  and keeps its unique index. Email uniqueness then does not depend on the collation the database was created
  with. The comparisons with `ToLower` stay as they are.
- Tags stay `List<string>`. The SQL Server provider stores a primitive collection as a JSON list. Tags are only
  read and written whole, so no query changes.
- Keys stay client-generated `Guid` values (`uniqueidentifier`). Enums stay stored as strings.
- SQL Server refuses two cascade paths to one table, and `learning_progress` had two from `users`: one directly,
  one through `flashcards` (error 1785, found when the migration was first applied). The database keeps the
  cascade through `flashcards`, because deleting a flashcard needs it. The direct foreign key to `users` becomes
  `ClientCascade`, so EF still deletes tracked progress entries and the database uses `NO ACTION`. The application
  never deletes users. A user deleted by hand in the database still loses their progress, through their
  flashcards.
- `UseOpenIddict()` and the longer client id (400 characters) stay as they are.

- Alternative: a separate normalized email column with a unique index, as in ASP.NET Core Identity. It is more
  robust, but it changes the entity and the services. Rejected for this change, because the collation and the
  test give the same guarantee.

### D3. Dates come back as UTC

SqlClient returns `datetime2` values with an unspecified kind. That would remove the `Z` from the dates that the
MCP tool returns as JSON. It would also make `ToUniversalTime()` in the edit conflict check shift values by the
machine's time zone. One convention in `FiszkiDbContext.ConfigureConventions` gives every `DateTime` and
`DateTime?` property a value converter that stores the value as UTC and reads it back with `Kind=Utc`, so the code
sees what Npgsql gave it.

- Alternative: `DateTimeOffset` properties and `datetimeoffset` columns. Rejected: it changes entities, DTOs and
  pages for no gain, because every value is UTC.

### D4. One new initial migration and one idempotent script

The Npgsql migrations cannot run on SQL Server. They are removed together with their snapshot, and one
`InitialCreate` is generated from the current model with the SQL Server provider. The scripts in
`docs/migrations/` are replaced by one script made with `dotnet ef migrations script --idempotent`. Applying the
schema stays a manual step, as today: `dotnet ef database update` locally, the script for a deployed database.
The old migrations stay in the git history.

- Alternative: migrations per provider in separate assemblies. Rejected: only one provider is supported (see
  Non-Goals).
- Alternative: `Database.Migrate()` at start. Rejected: it changes how schemas are managed, and it would make the
  start wait for the database.

### D5. Checking the database after the start

A `BackgroundService` in `Fiszki.Services/Hosting`, registered by both hosts outside test mode, replaces the
synchronous checks. It runs after the server has started. It calls `CanConnectAsync` repeatedly with a growing
delay for up to about two minutes, then logs `DatabaseReachable` at the first success, or `DatabaseUnreachable`
at Error once the time is up. The event names and ids stay as they are (requirement "Log events have stable
names"). A failure of the check is logged and no longer stops the website, as the requirement "Start does not
wait for the database" asks.

`PreRegisteredClientsSeeder` becomes a `BackgroundService` as well. Its upserts wait for the start and go through
the retrying strategy of D1. Test mode keeps its synchronous `EnsureCreated` and seeding before the start, because
the functional tests expect the seeded data on their first request. For the same reason the seeder still runs
before the start in test mode: the integration tests use the pre-registered test client on their first request.

Starting the check right away has one more benefit: a database that has been idle starts waking up while the
first visitor is still on a page that does not need it.

- Alternative: the synchronous check with a longer timeout. Rejected: the first visitor would wait for it.
- Alternative: no check at all. Rejected: the requirement "Startup is logged" asks for it.

### D6. Database spans from SqlClient

Both `TelemetrySetup` classes replace the `Npgsql` activity source with the OpenTelemetry SqlClient
instrumentation. It records the statement text and no parameter values, as the requirement "No credentials in
traces" asks. The `Npgsql` entries of both `appsettings.json` files are removed. Entity Framework Core stays
under the library rule of the requirement "Which logs are sent", and the existing log privacy tests keep checking
it.

### D7. Database tests against SQL Server in a container

A new project `Fiszki.DatabaseTests` (xUnit and FluentAssertions, like `Fiszki.Tests`) starts SQL Server with
`Testcontainers.MsSql`. It uses one container per test run, created by a collection fixture, with the same image
tag as the local compose file. The fixture creates the schema with `MigrateAsync()`, so every run also tests the
migration. Each test works on its own users, so tests do not depend on each other.

What the tests cover:
- the migration applies to an empty database, and the idempotent script can run a second time;
- the leaderboard query, with archived counts and ties;
- archiving, restoring and deleting flashcards, and the counts of the MCP flashcards tool;
- one account per email address whatever its letter case, through the registration service and the unique index;
- dates read back as UTC, and the edit conflict check;
- tags kept in their order;
- the OpenIddict store with retries on: creating an application, an authorization and tokens, and disconnecting
  an app on the Connected Apps service.

The tests use their own project so that `dotnet test Fiszki.Tests` stays fast and runs without Docker. In CI the
project is in `Fiszki.sln`, so the Build job compiles it, and the Unit Tests job runs it as one more step with
`if: ${{ !cancelled() }}`, like the MCP server and architecture tests. The jobs, the status check and the
deployments do not change. `ubuntu-latest` runners have Docker.

- Alternative: a `services:` container in the workflow. Rejected: local runs would need a second setup, and the
  goal is one setup everywhere.
- Alternative: SQLite or the in-memory provider. Rejected: neither is the engine of production.

### D8. Local development with a compose file

`database/compose.yaml` starts one SQL Server service with the image `mcr.microsoft.com/mssql/server:2025-latest`
(`platform: linux/amd64`, a named volume for the data). Its port 1433 is bound to 127.0.0.1 only. The local
PostgreSQL works the same way today: the server gets a password that is used only locally, written in the compose
file and in the `appsettings.Development.json` files of both hosts, which point to that server. The file stays
separate from `monitoring/compose.yaml`, because the database is needed always and the monitoring stack only
sometimes.

The image is published for amd64 only. On Apple Silicon it runs under Docker Desktop's Rosetta emulation, which
the README mentions. The `PostgreSQL/` exclusion in `Fiszki.csproj` goes. The local data folder is ignored by git,
so a developer can delete it.

### D9. The functional test project without PostgreSQL

Removed: `TestFlashcardSeedingService`, `TestUserManagementService`, `DatabaseCleanupService`, the commented-out
`DatabaseCleanupHooks`, `DatabaseCleanup.md`, the `FISZKI_DB_CONNECTION_STRING` fallback and the project's
Npgsql package. The step "I have dummy flashcards in my account" keeps its text in `FlashcardDeletion.feature`,
but its binding no longer touches a database. The flashcards come from the test-mode seeder, as they already do
in CI.

### D10. Documentation

The README describes the stack, the prerequisites and the local setup with SQL Server in a container (D8), and
names Azure SQL Database as the database service, without any plan or configuration detail. The About
Technicalities page names the new database service (requirement "No operational details" of
`about-technicalities-page`). The wiki is refreshed by the wiki ingest when the change is archived.

## Risks / Trade-offs

- [The same LINQ translates differently on SQL Server] → The database tests run the queries that matter (D7),
  and the switch ends with a manual check of every page and both MCP tools.
- [OpenIddict's own transactions clash with the retrying strategy] → The OpenIddict paths run in the database
  tests with retries on. A failing operation is wrapped in the execution strategy.
- [The first action after a quiet period waits for the database] → The check of D5 wakes the database as soon as
  an application starts, and retries make the action wait instead of fail. Accepted.
- [On a brand-new database, an OAuth request in the first moments after the start can find no pre-registered
  client] → This only happens on the first start against an empty database. The data copy brings the clients
  along.
- [SQL Server under emulation on Apple Silicon is not officially supported and can break after a macOS or Docker
  update] → CI runs the same image natively on amd64. The README says how to enable the emulation.
- [The data copy misses or changes rows] → The copy keeps every key. It is checked by row counts per table and
  spot checks of dates, tags and email letter case.
- [Going back loses data written after the switch] → The old database is kept for a waiting period, and the copy
  can run in the other direction.
- [Each pipeline run takes a little longer while the image is pulled] → Accepted.

## Migration Plan

1. The pull request passes CI, the database tests included.
2. Outside the repository: the new database is prepared, the idempotent script creates its schema, and a trial
   copy of the data is checked.
3. Switch: both applications are stopped, the data is copied a last time, the connection settings of both
   applications are changed, and the pull request is merged. CI deploys the website and, because
   `Fiszki.Database` changed, the MCP server. Both applications start, and every page and both MCP tools are
   checked by hand.
4. The old database is kept for a waiting period, then removed after a final backup.

Rollback: revert the merge, which deploys the previous version, and restore the old connection settings. Data
written after the switch is copied back if it matters.

## Open Questions

- Which OpenTelemetry package gives SqlClient spans in a stable release when this is implemented: the SqlClient
  instrumentation or the Entity Framework Core instrumentation. Either satisfies D6.
- The exact retry window of the start check (D5): about two minutes, to be tuned when the database's first
  connection is measured.
