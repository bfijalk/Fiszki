# Proposal

## Why

Fiszki keeps its data in Azure Database for PostgreSQL. Azure SQL Database costs less to run for a project of
this size, so the website and the MCP server move their data there. Entity Framework Core and LINQ stay. What
changes is the database provider, the migrations and the few parts of the model that only PostgreSQL has.

The new database can take a while to accept its first connection, for example after it has not been used for some
time. Today both applications check the database synchronously before they answer any request, so a slow first
connection would delay the start and be logged as an unreachable database.

## What Changes

- Both applications use the SQL Server provider of Entity Framework Core instead of Npgsql: Azure SQL Database
  when deployed, SQL Server in a container on a developer machine and in CI. Database operations are retried on
  transient failures. **BREAKING** for local development: a developer runs SQL Server in a container (a compose
  file is added) instead of a local PostgreSQL. Existing local PostgreSQL databases are not migrated.
- The model drops what only PostgreSQL has: the `citext` column type of the email address and the `citext` and
  `pgcrypto` extensions. An email address still has one account whatever its letter case. The email column gets
  an explicit case-insensitive collation and a length limit, so it can be indexed. Flashcard tags are kept as a
  JSON list instead of a PostgreSQL array. Every date read from the database is UTC, as it is today.
- The five PostgreSQL migrations are replaced by one initial migration for SQL Server, and the manual SQL scripts
  in `docs/migrations/` by one idempotent script for it. **BREAKING** for existing databases: the schema is created
  anew, and the data of the deployed applications is copied once from the old database.
- Neither application waits for the database before it answers requests. The database check at start and the
  storing of the pre-registered OAuth clients run in the background after the start. While the first connection
  is being retried, the database is not reported as unreachable.
- Traces show database commands through the SqlClient instrumentation instead of Npgsql, still without parameter
  values. The `Npgsql` log level entries are removed.
- New database integration tests run against SQL Server in a container, started by the tests themselves, the same
  way on a developer machine and in CI, as a step of the unit test job. They cover what the in-memory provider
  cannot show: the migration, the queries of the leaderboard and of archiving, email uniqueness, dates and the
  OAuth store. The unit tests and the functional (browser) tests stay on the in-memory database.
- The PostgreSQL helpers of the functional test project are removed: `TestFlashcardSeedingService`,
  `TestUserManagementService`, `DatabaseCleanupService`, the commented-out `DatabaseCleanupHooks`,
  `DatabaseCleanup.md` and the database access of the step "I have dummy flashcards in my account". They never
  reach the database of the application under test, which is the in-memory database of test mode, so the browser
  tests do not change.
- The README, the About Technicalities page and, when the change is archived, the wiki describe the new database.
- Preparing the new database, copying the data, switching the deployed applications and removing the old database
  happen outside the repository and are not described here.
- What a user sees does not change.

## Capabilities

### New Capabilities
_None._

### Modified Capabilities
- `observability`: "Startup is logged": the start does not wait for the database, and a database whose first
  connection takes a while is not reported as unreachable. "What a trace shows": spans for database queries
  rather than PostgreSQL queries.
- `ci-cd-pipeline`: "Build and unit tests run on every pipeline run": the unit test job also runs the database
  integration tests against the production database engine in a container.
- `user-registration`: adds that an email address can have only one account whatever its letter case. This is
  already how it works, and it now gets a test against the real database engine.

## Impact

- Code:
  - `Fiszki.Database`: `FiszkiDbContext` (no PostgreSQL extensions, a UTC convention for dates),
    `UserConfiguration`, the design-time factory, and the `Migrations` folder replaced by one initial migration.
  - The website: `Program.cs` (provider, retries, background database check), `PreRegisteredClientsSeeder`
    (also its log message, which names a PostgreSQL script), `Observability/TelemetrySetup.cs`, `appsettings.json`,
    `appsettings.Development.json`, the `PostgreSQL/` exclusion in `Fiszki.csproj` and the About Technicalities
    page.
  - The MCP server: `Program.cs`, `Observability/TelemetrySetup.cs`, `appsettings.json`,
    `appsettings.Development.json`.
  - `docs/migrations/`: one idempotent SQL Server script instead of the PostgreSQL scripts.
- Dependencies: adds `Microsoft.EntityFrameworkCore.SqlServer`, the OpenTelemetry SqlClient instrumentation and,
  for tests, `Testcontainers.MsSql`. Removes `Npgsql.EntityFrameworkCore.PostgreSQL` from every project.
- Tests: a new database integration test project in `Fiszki.sln`. The PostgreSQL helpers of
  `Fiszki.FunctionalTests` are removed.
- CI: `.github/workflows/ci-cd.yml` runs the new tests as one more step of the Unit Tests job. Its jobs, its
  status check and its deployments are otherwise unchanged.
- Local development: a compose file that starts SQL Server, and README instructions for it.
- Documentation: the README and the About Technicalities page. The wiki is refreshed by the wiki ingest when the
  change is archived.
- Operations outside the repository: a new database, its schema, a one-off copy of the data, new connection
  settings for both deployed applications, and the removal of the old database after a waiting period.
