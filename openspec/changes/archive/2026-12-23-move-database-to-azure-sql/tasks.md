# Tasks

## 1. Functional test project without PostgreSQL

- [x] 1.1 Remove `TestFlashcardSeedingService`, `TestUserManagementService`, `DatabaseCleanupService`, the
  commented-out `DatabaseCleanupHooks`, `DatabaseCleanup.md`, the `FISZKI_DB_CONNECTION_STRING` fallback and the
  Npgsql package from `Fiszki.FunctionalTests`. Keep the step "I have dummy flashcards in my account" with a
  binding that touches no database and says the flashcards come from the test-mode seeder (design D9). Verify
  that `dotnet build Fiszki.FunctionalTests.sln` succeeds, that `grep -rn -i npgsql Fiszki.FunctionalTests
  --include='*.cs' --include='*.csproj'` finds nothing, and that the browser tests pass against `./test-mode.sh`,
  `FlashcardDeletion.feature` included
  - Done on 2026-12-23. The packages and the project reference used only by the removed helpers went too
    (EF Core, BCrypt, `Fiszki.Database`), and so did the unused PostgreSQL connection string in the project's
    `appsettings.json`. The build succeeds with 0 warnings, and the grep finds nothing. The browser tests ran
    against the website started as `test-mode.sh` starts it, but on port 5055 with `FISZKI_BASE_URL`, because
    macOS's AirPlay receiver holds port 5000 on this machine. Result: 53 passed, 1 skipped, and 1 failed, the only
    scenario of `AiGenerationAvailability.feature`, whose create card modal was checked before it appeared. That
    scenario passed when run again together with `FlashcardDeletion.feature`. It is a timing flake that this
    change does not touch.

## 2. SQL Server for local development

- [x] 2.1 Add `database/compose.yaml` with one SQL Server service: image `mcr.microsoft.com/mssql/server:2025-latest`,
  `platform: linux/amd64`, port 1433 bound to 127.0.0.1, a named data volume, a local-only administrator password
  and a health check (design D8). Verify on Apple Silicon with Docker Desktop's Rosetta emulation that
  `docker compose -f database/compose.yaml up -d` reports the service healthy and that `sqlcmd` in the container
  answers `SELECT @@VERSION`
  - Done on 2026-12-23 on Apple Silicon (Docker Desktop 29.10, Virtualization Framework). The service was
    healthy after about 15 seconds, and `sqlcmd` answered "Microsoft SQL Server 2025 (RTM-CU11-GDR) - 17.0.5075.4
    (X64)".
- [x] 2.2 Remove the `PostgreSQL/` exclusion from `Fiszki.csproj` (`DefaultItemExcludes`); verify that
  `dotnet publish Fiszki.csproj --configuration Release` succeeds and that its output contains no file from the
  nested projects or from `monitoring/`
  - Done on 2026-12-23. The publish succeeds, and its output holds only the website, `wwwroot` and the
    `appsettings` files. The local `PostgreSQL/` data folder holds no file of a kind the Web SDK picks up.

## 3. Provider, model and migration

- [x] 3.1 Replace `Npgsql.EntityFrameworkCore.PostgreSQL` with `Microsoft.EntityFrameworkCore.SqlServer` (the
  EF Core 10.0 version already used) in every project that references it. Register
  `UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure())` in `Program.cs`,
  `Fiszki.McpServer/Program.cs` and the design-time factory (design D1). Point both `appsettings.Development.json`
  files to the local server of 2.1. Verify that `dotnet build Fiszki.sln --configuration Release` succeeds with no
  new warnings and that `grep -rn -i npgsql --include='*.cs' --include='*.csproj' .` finds only the old migrations
  (removed in 3.4)
  - Done on 2026-12-23, together with 3.2 to 3.4, because the old migrations and `HasPostgresExtension` do not
    compile without Npgsql. Only `Fiszki.Database` referenced the package. SqlClient brings
    `Microsoft.Bcl.Cryptography` 10.0.2, which has a known high severity vulnerability (GHSA-jhxf-6qff-p2jg, NU1903
    in every project), so `Fiszki.Database` pins the fixed 10.0.16. The Release build has no new warnings: the
    warnings left are in files this change does not touch. The grep now finds only the `Npgsql` activity source of
    both `TelemetrySetup` classes, which 5.1 replaces. The made-up database error in the MCP server's error test
    now names SqlClient.
- [x] 3.2 Remove both `HasPostgresExtension` calls. Give the email column `HasMaxLength(255)`, the collation
  `SQL_Latin1_General_CP1_CI_AS` and its unique index (design D2). Verify that `dotnet test Fiszki.Tests` and
  `dotnet test Fiszki.McpServer.Tests` pass
  - Done on 2026-12-23. SQL Server refused the schema with error 1785 (two cascade paths from `users` to
    `learning_progress`), so the foreign key from `learning_progress` to `users` is now `ClientCascade`, which
    cascades in EF only. The cascade through flashcards stays in the database. Design D2 records this.
    `Fiszki.Tests` (523) and `Fiszki.McpServer.Tests` (65) pass, as does `Fiszki.ArchitectureTests` (19).
- [x] 3.3 Add the UTC convention for every `DateTime` and `DateTime?` property in
  `FiszkiDbContext.ConfigureConventions` (design D3). Add a unit test with the in-memory provider: a value stored
  with an unspecified kind is read back with `Kind=Utc` and the same ticks. Verify that `dotnet test Fiszki.Tests`
  passes
  - Done on 2026-12-23: `Fiszki.Database/UtcDateTimeConverter.cs`, and `Fiszki.Tests/Persistence/UtcDateTimeConventionTests.cs`
    with three tests. They check that every date property of the model, OpenIddict's included, uses the converter;
    that a value of unspecified kind comes back as UTC with the same ticks; and that a local time is stored as UTC.
- [x] 3.4 Remove the five Npgsql migrations and their snapshot, generate one `InitialCreate` with the SQL Server
  provider, and replace the scripts in `docs/migrations/` with one script from
  `dotnet ef migrations script --idempotent` (design D4). Update the `PreRegisteredClientsSeeder` log message that
  names the old OpenIddict script so that it names the new one. Verify that `dotnet ef database update` creates the
  schema on the local server of 2.1, that the script runs twice on an empty database without an error, and that
  `dotnet ef migrations has-pending-model-changes` reports none
  - Done on 2026-12-23: migration `20261223132210_InitialCreate` and `docs/migrations/20261223132210_InitialCreate.sql`.
    `dotnet ef database update` created the seven tables and the history table. On a scratch database the script
    ran twice without an error and recorded the migration once. `sqlcmd` needs `-I`, because it turns
    `QUOTED_IDENTIFIER` off and OpenIddict's filtered indexes need it on; `dotnet ef`, SSMS and the Azure portal's
    query editor have it on. The README (7.1) says so. `has-pending-model-changes` reports "No changes have been
    made to the model since the last migration".

## 4. Start without waiting for the database

- [x] 4.1 Add a `BackgroundService` in `Fiszki.Services/Hosting` that, after the start, calls `CanConnectAsync`
  repeatedly with a growing delay for up to about two minutes, then logs `DatabaseReachable` at the first success
  or `DatabaseUnreachable` at Error when the time is up. Keep the event names and ids. Make the window
  configurable for tests. Register it in both hosts outside test mode, and remove the synchronous checks from both
  `Program.cs` files (design D5). Add unit tests with a database that fails twice and then answers (one
  `DatabaseReachable`, no `DatabaseUnreachable`) and with one that never answers within a short window (one
  `DatabaseUnreachable` at Error). Change `StartupLoggingTests` to wait for `DatabaseReachable` instead of
  expecting it at once (spec observability, "Start does not wait for the database"). Verify that
  `dotnet test Fiszki.Tests`, `dotnet test Fiszki.McpServer.Tests` and `dotnet test Fiszki.ArchitectureTests` pass
  - Done on 2026-12-23: `Fiszki.Services/Hosting/DatabaseStartupCheck.cs`, registered with
    `AddDatabaseStartupCheck()` by both hosts. It waits for `ApplicationStarted`, then tries with a delay of 1 s
    that doubles up to 15 s, within a window of 2 minutes (`DatabaseStartupCheckOptions`). An attempt that throws
    counts as a failed one. The probe is an `IDatabaseProbe`, so the tests can fake it. In the website, test mode
    keeps its synchronous creation and seeding; a failure outside test mode no longer stops the start. The test-mode
    message now names SQL Server. `DatabaseStartupCheckTests` adds five tests: the two of this task, an attempt
    that throws, no check before the start and no hold-up of the start, and nothing logged when stopped before the
    start. `StartupLoggingTests` waits for the event and checks that no `DatabaseUnreachable` comes. Result:
    `Fiszki.Tests` 528, `Fiszki.McpServer.Tests` 65 and `Fiszki.ArchitectureTests` 19, all passing.
- [x] 4.2 Turn `PreRegisteredClientsSeeder` into a `BackgroundService` whose upserts run after the start (design
  D5). Verify that the OAuth integration tests in `Fiszki.Tests` pass and that a pre-registered client is stored
  when the website starts against the local server of 2.1
  - Done on 2026-12-23. Outside test mode the upserts wait for `ApplicationStarted`. In test mode they still run
    before the start, because the integration tests in the Test environment use `fiszki-test-client` on their first
    request; design D5 records this. `Fiszki.Tests` (528) and `Fiszki.ArchitectureTests` (19) pass. The website in
    the Development environment against the local server logged "Now listening", then "The database can be
    reached" and "Pre-registered OAuth client fiszki-test-client is ready", and the client is in
    `OpenIddictApplications`.
- [x] 4.3 Check the spec scenarios by hand. With the local server stopped (`docker compose -f database/compose.yaml
  stop`), start the website: the home page is shown at once. Start the server within the window: the log shows
  `DatabaseReachable` and no `DatabaseUnreachable`. Repeat with the server left stopped: one
  `DatabaseUnreachable` at Error is logged and the home page still answers. Record the result under this task
  - Done on 2026-12-23, website in the Development environment.
    - Slow first connection: the website listened at 14:32:06, and its home page answered 200 in 2.4 s (the first
      request after the start) with the server stopped. The server was started at 14:32:24, and the log showed "The
      database can be reached" at 14:32:51, with no `DatabaseUnreachable`.
    - Server left stopped: the website listened at 14:33:39, and exactly one `DatabaseUnreachable` (1004, Error)
      came at 14:35:39. The home page still answered 200 after it.
    - Found on the way: with the local server stopped, the pre-registered client is not stored, because a refused
      connection (SqlClient error 10061) is not a transient error for EF's retries. On Azure SQL the error while a
      database wakes up (40613) is transient, and the list of pre-registered clients is empty in production. The
      seeder's message now says to check that the database can be reached, and that the client is stored at the
      next start. The README (7.1) says to start the database before the website.

## 5. Database spans and log levels

- [x] 5.1 Replace the `Npgsql` activity source in both `TelemetrySetup` classes with the OpenTelemetry SqlClient
  instrumentation (or the EF Core instrumentation, whichever has a stable release; design D6), and remove the
  `Npgsql` entries from both `appsettings.json` files. Verify that `dotnet test Fiszki.Tests` and
  `dotnet test Fiszki.McpServer.Tests` pass, the log privacy tests included. Then run the website with its
  `http-telemetry` profile against the local server and the monitoring stack, open the flashcard list and check in
  Grafana that the trace has a span for each query as a child of the event, without parameter values (spec
  observability, "What a trace shows" and "No credentials in traces"). Record the result under this task
  - Done on 2026-12-23 with `OpenTelemetry.Instrumentation.SqlClient` 1.22.0, which is stable; the EF Core
    instrumentation is beta only. Its `SetDbQueryParameters` option is not public in the stable release, so
    parameter values cannot be recorded at all. `Fiszki.Tests` (528), `Fiszki.McpServer.Tests` (65) and
    `Fiszki.ArchitectureTests` (19) pass. The website ran with the settings of the `http-telemetry` profile, but on
    port 5057 because another local instance held 5290. A browser run then registered a user, created a flashcard
    and opened the flashcard list again. In Grafana (Tempo), "Route /flashcards" had five database spans as
    children (`SELECT [flashcards]` and `SELECT [users]`) and "onclick Register.HandleRegister" had two (`SELECT`
    and `INSERT [users]`). Their attributes were `db.system.name`, `db.namespace`, `db.query.summary` and
    `db.query.text`, with placeholders such as `@userId` and `?`. Neither trace contained the password, the email
    address, the flashcard text or any `db.query.parameter` attribute. In the same run, registering again with the
    address in other letter case was refused with "An account with this email address already exists."

## 6. Database tests against SQL Server

- [x] 6.1 Create `Fiszki.DatabaseTests` (xUnit, FluentAssertions, `Testcontainers.MsSql`) and add it to
  `Fiszki.sln`. Add a collection fixture that starts one container per run with the image tag of
  `database/compose.yaml` and creates the schema with `MigrateAsync()` (design D7). Verify that
  `dotnet test Fiszki.DatabaseTests` passes locally with Docker running, and that `dotnet test Fiszki.Tests` still
  runs without Docker
  - Done on 2026-12-23. `Fiszki.DatabaseTests/SqlServerFixture.cs` reads the image from `database/compose.yaml`,
    starts it with `MsSqlBuilder`, migrates a shared database, and can make empty or migrated databases of their
    own for tests that need them. Locally (Apple Silicon, amd64 image under emulation) the 20 tests of 6.2 to 6.6
    pass in about 4 s, plus about 10 s for the container. `Fiszki.Tests` does not depend on Testcontainers
    (`dotnet nuget why`), so it runs without Docker. Docker was not stopped to show it, because other local
    containers were running. The website project excludes `Fiszki.DatabaseTests/**`.
- [x] 6.2 Add tests: the migration applies to an empty database and the idempotent script of 3.4 runs a second
  time without an error; verify they pass
  - Done on 2026-12-23: `MigrationTests`, 2 tests. They also check that no model change is pending and that
    the script records every migration once.
- [x] 6.3 Add tests of the leaderboard query (points with archived flashcards, ties ordered by the time the score
  was reached) and of archiving, restoring and deleting flashcards with the counts of the MCP flashcards tool;
  verify they pass
  - Done on 2026-12-23: `LeaderboardQueryTests` (2 tests, each on a database of its own, because the ranking
    covers every active user) and `FlashcardQueryTests` (4 tests). Beyond the task, these cover inactive users left
    out of the ranking, learning progress deleted with its flashcard, and a user deleted directly in the database
    taking their flashcards and progress along (the cascade of design D2).
- [x] 6.4 Add tests of email uniqueness. Registering `Anna.Nowak@Example.com` after `anna.nowak@example.com` is
  refused with "An account with this email address already exists.", a new address keeps its letter case, and a
  direct insert of an address that differs only in case is refused by the unique index (spec user-registration,
  "One account per email address, whatever its letter case"); verify they pass
  - Done on 2026-12-23: `EmailUniquenessTests`, 4 tests, including a sign-in with the address in other letter
    case.
- [x] 6.5 Add tests: dates of flashcards and users are read back with `Kind=Utc` and the same value, the edit
  conflict check accepts the `UpdatedAt` read from the database and refuses another one, and tags come back in
  their order; verify they pass
  - Done on 2026-12-23: `DateAndTagTests`, 3 tests. `datetime2` keeps every tick, and the tags include Polish
    letters.
- [x] 6.6 Add tests of the OpenIddict store with retries switched on: creating an application, an authorization
  and tokens, and disconnecting an app through the Connected Apps service. If a test fails because of the
  retrying strategy, wrap that operation in the execution strategy (design D1); verify they pass
  - Done on 2026-12-23: `OpenIddictStoreTests`, 5 tests. They cover the store's retrying strategy, a
    pre-registered client created and then updated through `OAuthClientDescriptors.UpsertAsync`, a connected app
    listed with its date in UTC and then disconnected with its tokens revoked, a token redeemed, and every app of
    a user disconnected. No operation needed the execution strategy.
- [ ] 6.7 Add a step to the Unit Tests job in `.github/workflows/ci-cd.yml` that runs `Fiszki.DatabaseTests` with
  `if: ${{ !cancelled() }}`, TRX results in `./test-results` and no coverage collection (spec ci-cd-pipeline,
  "Build and unit tests run on every pipeline run"). Verify that on the pull request's run the step runs and
  passes, and that a failing database test pushed on a throwaway branch fails the Unit Tests job and the required
  status check
  - In progress (2026-12-23). The step was added after the architecture tests, and the workflow parses. Locally,
    the CI command (`dotnet test ... --configuration Release --no-build --logger trx`) runs the 20 tests and
    passes. On pull request #46, run 51361347946 passed every job: in the Unit Tests job, the unit (528), MCP
    server (65), architecture (19) and database (20) tests, the database tests with SQL Server in a container on
    the runner; then the functional tests and the required status check. The main run after the merge
    (51367997110) passed the same way and deployed both applications. Left open when the change was archived: no
    run with a failing database test on a throwaway branch exists, so it is not shown that a failing database test
    stops the pipeline. The step has the same `if` and the same place in the job as the MCP server and architecture
    tests, whose failures do stop it.

## 7. Documentation

- [x] 7.1 Update the README: the stack and prerequisites (Docker, and Rosetta on Apple Silicon), the local setup
  with `database/compose.yaml` and `dotnet ef database update`, the note on database spans, and the deployment
  text, which names Azure SQL Database without any plan or configuration detail. Remove the PostgreSQL
  installation steps. Verify that the local setup commands work as written on a clean clone
  - Done on 2026-12-23. The README also covers the database tests, the single idempotent script with
    `QUOTED_IDENTIFIER` (`sqlcmd -I`), the advice to start the database before the applications, and the new
    folders in the project structure. Verified on a copy of the working tree without build output, with
    `fiszki_dev` dropped first. `docker compose ... up -d`, `dotnet ef database update ...`, `dotnet user-secrets
    init`, `dotnet run` (with `--urls`, because another local instance held the profile's port) and
    `dotnet test Fiszki.DatabaseTests` (20 passed) all work. `dotnet restore` and `dotnet test` without a target
    failed in the repository root, where a project and two solutions sit; this was true before this change too.
    They now name `Fiszki.sln`. Left as they were: the README's older pipeline claims (automatic migrations,
    health checks, auto-scaling), which the wiki already lists as discrepancies.
- [x] 7.2 Name Azure SQL Database as the database service on the About Technicalities page, with its role and no
  plan, size, region or other configuration (spec about-technicalities-page, "No operational details"); verify
  that the page shows it and that the tests of the page pass
  - Done on 2026-12-23. The page now has Azure SQL Database in the stack, SQL Server in the data access layer,
    and a "SQL Database" card with service type Azure SQL Database, used by the website and the MCP server, with
    automated backups and encrypted connections. It also has a "Database Tests" line in the testing strategy. The
    page served in test mode shows these texts, has the title "About Technicalities - Fiszki", and no longer
    mentions PostgreSQL. The browser tests of `Navigation.feature`, which cover the page's menu entry, pass (3).
    The page has no other automated test.

## 8. Preparing the deployed database

- [x] 8.1 Outside the repository, prepare the new database and create its schema with the idempotent script of
  3.4. Verify that the tables of the model and the migrations history table exist
  - Done on 2026-12-23. The schema was created with `dotnet ef database update` from a developer machine, which
    applies the same migration that the script holds; `MigrationTests` shows that the two agree. The seven tables
    of the model and the migrations history table exist, with the migration recorded once. How the database is set
    up is kept outside the repository.
- [x] 8.2 Make a trial copy of the deployed data with a one-off program that is not kept in the repository. It
  copies every table in key order with the keys unchanged, the OpenIddict tables included. Verify by row counts per
  table and spot checks of dates, tags and email letter case. Under this task, record only whether the counts
  matched: no numbers and no data
  - Done on 2026-12-23, as the final copy of the switch rather than a trial. The pull request had already been
    merged and both applications deployed, so the old database received no more writes. The program copied the
    seven tables in one transaction with the keys unchanged. Every table's counts matched, and a comparison of
    every row and every column (tags, UTC dates, email letter case included) found no difference.

## Workflow follow-up

- Archive the change in its pull request before the merge. As configured, the wiki ingest runs as the last step
  of the archive.
  - Done otherwise: pull request #46 was merged first, so the archive and the wiki ingest came in a pull request of
    their own on 2026-12-23.
- Switch (Migration Plan, step 3): stop both deployed applications, copy the data a last time, change their
  connection settings, merge the pull request so that CI deploys the website and the MCP server, then check every
  page and both MCP tools and look for `DatabaseReachable` without `DatabaseUnreachable` in the logs.
  - Done on 2026-12-23 in another order. The merge came first, and its deployment left the old database without
    writes. Then the data was copied (8.2), and the connection settings of both applications were changed, which
    restarted them, so nothing had to be stopped. Both applications connected to the new database. The home page
    answered, and an OAuth request that reads the database got the expected error for an unknown client. The user
    checked the applications and reported that everything works.
- After the waiting period: take a final backup of the old database and remove it.
