---
title: CI/CD pipeline and application startup
type: architecture
summary: What the GitHub Actions workflow really does (jobs and their conditions, browser tests on pull requests only, the database tests against SQL Server in the unit test job, the required status check decided by event, the website deploy after every push to main whose status check passed, the MCP server deploy only when its inputs changed, manual runs, and why main does not repeat the browser tests) and what the website does at startup (pipeline, OAuth server, local telemetry, test-mode seeding before the start, the database check after it, and the Development environment the browser tests actually run in), including what is not there: migrations, a post-deploy health check, rollback, scanning.
tags: [ci, cd, pipeline, github-actions, workflow, deployment, deploy, azure, app-service, startup, program, database-initialization, database-tests, testcontainers, sql-server, startup-check, migrations, test-mode, seeding, health-check, rollback, functional-tests, e2e, browser-tests, playwright, pull-request, required-status-check, merge-gate, ruleset, up-to-date-branch, coverage, mcp, deploy-mcp, artifacts, manual-run, workflow-dispatch, architecture-tests, archunit, telemetry, metrics, otlp, hosting-environment, dotnet-run, launch-profile, logging]
sources:
  - .github/workflows/ci-cd.yml
  - openspec/specs/ci-cd-pipeline/spec.md
  - README.md
  - Program.cs
  - Fiszki.Services/Services/TestDataSeeder.cs
  - test-mode.sh
  - Fiszki.csproj
  - Fiszki.sln
  - OAuth/Setup/OAuthServerSetup.cs
  - Observability/TelemetrySetup.cs
  - Properties/launchSettings.json
  - AiGeneration/AiGenerationStartup.cs
  - Fiszki.Services/Hosting/StartupLog.cs
  - Fiszki.Services/Hosting/DatabaseStartupCheck.cs
  - Fiszki.McpServer/Program.cs
  - Fiszki.DatabaseTests/SqlServerFixture.cs
verified_commit: 4ff449cb51120d79e1fba0f028fe9959aa465f9d
confidence: high
---

# CI/CD pipeline and application startup

## Responsibility

How the code is built, tested and deployed, and what the application does when it starts. The
in-app claims about both are compared with this page in [[information-pages]]. The layers and the
database provider are in [[application-layers]].

## CI/CD pipeline

One workflow, `.github/workflows/ci-cd.yml`, with seven jobs. It uses the .NET 10 SDK and the
`Fiszki.sln` solution, which holds two applications: the website (`Fiszki.csproj`) and the MCP server
(`Fiszki.McpServer`, see [[mcp-server]]).

**When it runs:** on a push to any branch, on a pull request into the main branch (opened, new commits,
reopened: the default activity types), and on a manual run (`workflow_dispatch`), which has one input,
`deploy_mcp`.

| Job (id) | Runs when | What it does |
|---|---|---|
| Build (`build`) | always | Restores and builds in Release; on the main branch also publishes the website and the MCP server into **separate folders** and uploads each as its own artifact |
| Unit Tests (`unit-tests`) | after Build | Runs, in Release and each also when an earlier one failed, the unit test project, the MCP server test project (`Fiszki.McpServer.Tests`), the architecture test project (`Fiszki.ArchitectureTests`, see [[application-layers]]) and the database test project (`Fiszki.DatabaseTests`, against SQL Server in a container the tests start themselves, see [[database]]), with TRX result files (code coverage collection only for the first two), and uploads the results; the job fails if any fails |
| Functional Tests (E2E) (`functional-tests`) | **pull requests only** (`github.event_name == 'pull_request'`), after Build and Unit Tests | Builds, installs the Playwright browser, **starts the application in test mode** in the background, waits until it answers, runs the browser tests, shows the application log if they fail, stops it and uploads the results |
| Required Status Check (`required-status-check`) | pull requests and pushes (not manual runs), always after the three above | Decides **by event, not by branch**: fails if Build or Unit Tests did not succeed; for a pull request also fails unless Functional Tests succeeded; for a push to any branch, main included, accepts Functional Tests as skipped (or succeeded) and fails only if they failed or were cancelled |
| Deploy to Azure (`deploy`) | a **push to main** whose status check succeeded, in a run that was not cancelled | Downloads the website artifact and deploys it to the website's production web app on Azure App Service |
| Detect MCP server changes (`changes`) | pushes and manual runs | Decides whether the MCP server must be deployed: on a manual run it copies the `deploy_mcp` input; on a push it compares the pushed commits and answers yes when `Fiszki.McpServer/`, `Fiszki.Services/`, `Fiszki.Database/`, the workflow file or the SDK and NuGet settings changed, and also when there is no usable previous commit (a new branch) |
| Deploy MCP server to Azure (`deploy-mcp`) | on main only, when the job above said yes: after a push whose status check succeeded, or after a manual run whose build and unit tests succeeded | Downloads the MCP server artifact and deploys it to the MCP server's own production web app on Azure App Service |

Both deploy jobs authenticate with credentials kept as repository secrets; their values and names are not
part of this wiki.

### What each kind of run does

| Run | Build and unit tests | Browser tests | Status check | Website deploy | MCP server deploy |
|---|---|---|---|---|---|
| Pull request into main | yes | yes | needs all three | no | no |
| Push to main (the merge of a pull request) | yes | skipped | passes with browser tests skipped | yes, if the check passed | only if its inputs changed |
| Push to another branch | yes | skipped | passes with browser tests skipped | no | no |
| Manual run on main | yes | skipped | not run | no | only with `deploy_mcp`, after build and unit tests passed |
| Manual run on another branch | yes | skipped | not run | no | no |

Notes:

- **Browser tests run once per change, on its pull request.** Every new commit on an open pull request
  runs them again for that commit; the push to main that the merge creates does not
  (`openspec/specs/ci-cd-pipeline/spec.md`, requirements "Functional tests run for pull requests into main"
  and "Functional tests do not run outside pull requests").
- **The status check's verdict depends on the event** (`.github/workflows/ci-cd.yml` job
  `required-status-check`; `openspec/specs/ci-cd-pipeline/spec.md`,
  requirements "Required status check on a pull request" and "Required status check on a push").
- **The website deploys after every push to main whose status check passed, without new browser tests**
  (`openspec/specs/ci-cd-pipeline/spec.md`,
  requirement "Production deployment does not repeat the functional tests"). Since the browser tests are
  skipped on every push, the `deploy` condition starts with `!cancelled()`, see "Behavior worth knowing".
- **Build and unit tests run on every run** (`openspec/specs/ci-cd-pipeline/spec.md`,
  requirement "Build and unit tests run on every pipeline run"), because the build produces the
  deployed artifacts and the unit tests check them.
- **The functional-test job gives the application a real AI key** taken from a repository secret and
  switches the fake model off (`OpenRouter__UseFakeModel=false`), so generation calls the real model there,
  see [[openrouter-integration]] and [[ai-generation-availability]]. Since only pull requests run that job,
  only pull requests call the real model from CI. An expired or revoked secret now fails the generation
  scenarios (the Generate page says AI generation is not available) instead of passing on placeholder cards,
  as it did until 2026-12-22.
- **A manual run builds and runs the unit tests, and deploys nothing except, on main with `deploy_mcp`
  set, the MCP server**, for example after its hosting settings changed. It runs no browser tests and no
  status check (the status check job runs for pull requests and pushes only).
- **The MCP server deploys only when something it is built from changed.** A change only to the website's
  own files (for example `Components/`) does not restart the MCP server; a change to the workflow file
  does.
- **A broken architecture rule stops the pipeline like a failing unit test:** the browser tests, the
  status check and both deployments all wait for the Unit Tests job.

Confirmed in practice (GitHub Actions runs, not in the repository): the run on main after the merge of
pull request #40 (run 49089175432) skipped the browser tests, passed the status check, deployed the website
and deployed the MCP server, because the workflow file had changed. A manual run on a branch other than
main (run 49089545847) built, ran the unit tests, skipped the browser tests and deployed nothing.

### Why main does not repeat the browser tests

Changes reach main only by merging a pull request that is **up to date with main** and whose browser tests
and status check passed on its latest commit; nobody can bypass this or push to main directly
(`openspec/specs/ci-cd-pipeline/spec.md`,
requirement "Main receives only up-to-date, tested pull requests"). So the code a merge puts on main is
exactly the code the pull request's browser tests ran on, and a second run would test the same code
again. This rule is a **repository ruleset**, a GitHub setting that is not stored in the repository; the
workflow does not check it (comments on jobs `functional-tests` and `required-status-check`; design D3 of
the archived change `run-functional-tests-only-on-pull-requests`). If the ruleset were relaxed, code could
reach production without browser tests, and the second run would be needed again.

**Not in the workflow:** a database migration step, a health check or smoke test after deployment,
an automatic rollback, a coverage report or quality gate (coverage is only collected), a security
scan, a staging step (both apps are deployed straight to production), a check on main that the merged pull
request's browser tests passed (the ruleset is relied on instead), and a deployment of the website from a
manual run. The only "health" wait is the loop that waits for the test-mode application to start, on pull
requests. The MCP server is not started by the browser tests; its own tests host it in memory.

The website project excludes the nested projects (tests, database tests, services, database, MCP server) and the
`monitoring/` stack folder from its own files, so publishing it does not copy their files into its output
(`Fiszki.csproj`, `DefaultItemExcludes`). The exclusion of the old local PostgreSQL data folder went with change
`move-database-to-azure-sql`.

## Application startup

`Program.cs` does the following, in this order:

1. **Registers services:** interactive server rendering, MudBlazor, the cookie setup (nobody is
   signed in with it, but its login path redirects direct visits to protected pages to `/login`), the
   authorization services and the per-connection authentication state ([[authentication-session]]),
   the database context (SQL Server with retries on transient failures, or in-memory in test mode; see
   [[database]]), outside test mode the database check that runs after the start, the application services and the
   OAuth authorization server for AI hosts (`OAuth/Setup/OAuthServerSetup.cs` `AddFiszkiOAuthServer`; see
   [[oauth-authorization]]) and, in the Development and Test environments only, OpenTelemetry metrics and,
   when an OTLP endpoint is set, traces (`Observability/TelemetrySetup.cs` `AddFiszkiTelemetry`; see
   [[local-observability]]).
2. **Builds the request pipeline.** Outside the Development environment it uses the `/Error` page
   and HSTS. Always: HTTPS redirection, the OAuth pages' transport security and availability checks,
   static files, anti-forgery, the rate limiter (before authentication, for the OAuth authorization
   endpoint), authentication and authorization, the interactive components, then the OAuth endpoints
   (`OAuth/Setup/OAuthServerSetup.cs` `MapFiszkiOAuthEndpoints`) and, in Development and Test only,
   `/metrics` (`Observability/TelemetrySetup.cs` `MapFiszkiMetrics`).
3. **Initializes the database.**
   - **Test mode:** creates the in-memory database and **seeds sample users and flashcards** on every
     start (`Fiszki.Services/Services/TestDataSeeder.cs` `SeedAsync`).
   - Before that, right after the application is built, the website logs its AI setup once: a missing
     application OpenRouter key, an ignored fake-model setting, a temporary or unusable encryption key for
     users' keys (`AiGeneration/AiGenerationStartup.cs` `LogAiGenerationSetup`). None of these stops the
     start, see [[ai-generation-availability]] and [[account-settings]].
   - **Otherwise:** nothing before the start. Once the server listens, the background service
     `Fiszki.Services/Hosting/DatabaseStartupCheck.cs` `DatabaseStartupCheck` tries to reach the database for up
     to two minutes and logs `DatabaseReachable`, or one `DatabaseUnreachable` at Error. Both events are declared
     once for both hosts in `Fiszki.Services/Hosting/StartupLog.cs` `StartupLog`. The MCP server does the same
     outside the Test environment. Nothing **applies migrations or creates the schema**. Until 2026-12-23 both
     hosts checked the database synchronously before `app.Run()`, so a slow database delayed the start
     (`openspec/specs/observability/spec.md`, requirement "Start does not wait for the database").
   - Test mode logs `TestDatabaseUsed` and the seeder logs `TestDataSeeded` with its counts; an initialization
     failure is `DatabaseInitializationFailed` at Critical. Until 2026-12-23 these were `Console.WriteLine`
     lines starting with `[Startup]`; now they are log events like every other, see [[application-logging]].
4. **Starts.** In test mode a failure in step 3 is logged as `DatabaseInitializationFailed` and ignored. Outside
   test mode the database never stops or delays the start: the check runs afterwards, and a database that
   cannot be reached is logged, not thrown (`Fiszki.Tests/Services/DatabaseStartupCheckTests.cs`; checked by hand
   with the local server stopped, recorded in the archived change `move-database-to-azure-sql`, task 4.3).

**Test mode** is on when the environment is `Test`, the `TestMode` setting is true or the
`--test-mode` argument is given (`Program.cs` `isTestMode`). `test-mode.sh` starts the application
that way on port 5000, which is what the functional tests and the CI job (pull requests only) rely on.
Both run it in the **Development** environment, not `Test`, see "Behavior worth knowing". `test-mode.sh`
also switches the fake AI model on (`OpenRouter__UseFakeModel=true`) unless `OPENROUTER_API_KEY` is set, in
which case it passes that key and uses the real model; and it exports `OTEL_EXPORTER_OTLP_ENDPOINT` and
`OTEL_EXPORTER_OTLP_LOGS_ENDPOINT` (unless already set), so a local browser test run sends its traces and logs to
the local monitoring stack; the CI job sets neither endpoint, so it records no traces and sends no logs, and the
metrics it collects in memory are never scraped ([[local-observability]], [[application-logging]]).

## Interactions

- **Database schema:** because neither the application nor the workflow applies migrations, the
  schema of a real database has to be created some other way (outside the repository's automation).
- **Test data:** the seeder creates the accounts and flashcards that the browser tests use; their
  details are intentionally not recorded in this wiki. It also creates 31 further active users without
  flashcards, so the [[leaderboard]] has a second page, and one user whose own OpenRouter key is a made-up
  key containing "rejected", for the browser test of [[ai-generation-availability]]; the key is encrypted with
  the protector of that run (`Fiszki.Services/Services/TestDataSeeder.cs` `RejectedSeededKey`).

## Behavior worth knowing (code reading)

- **A job condition without a status function hides an implicit `success()`.** GitHub Actions evaluates
  such a condition as `success() && ...`, and `success()` is false when **any** upstream job of the run was
  skipped, even one the job depends on only indirectly. After change
  `run-functional-tests-only-on-pull-requests` (pull request #38) the browser tests are skipped on every
  push, so the `deploy` job was skipped too and the website was not deployed until change
  `update-about-technicalities-page` (pull request #40) added `!cancelled()`:
  `${{ !cancelled() && github.event_name == 'push' && github.ref == 'refs/heads/main' && needs.required-status-check.result == 'success' }}`
  (`.github/workflows/ci-cd.yml` job `deploy`; design D6 of the archived change). The status check alone
  decides whether a push may deploy; a cancelled run deploys nothing. `deploy-mcp` was never affected,
  because its condition starts with `always()`.
- A deployment to production is not preceded by a migration, and nothing checks that the deployed
  application is healthy; a failed deployment would not roll back by itself.
- The test-mode application and the production application run the same code but with different
  database providers, so behavior that depends on SQL Server (the case-insensitive email collation, the
  cascades, the tags stored as JSON, the UTC conversion; see [[user-entity]]) is not exercised by the browser
  tests. The database tests in the Unit Tests job run it against SQL Server in a container, on every run
  ([[database]]).
- The browser tests run on a Debug build in test mode, on pull requests as before, so not running them on
  main loses no coverage of the Release build (design of the archived change
  `run-functional-tests-only-on-pull-requests`).
- **The browser tests' website runs in the Development environment.** The CI job and `test-mode.sh` pass
  `--environment Test` to `dotnet run`, but the .NET 10 SDK takes `-e|--environment` as its own option for
  setting an environment variable, and `dotnet run` applies the first launch profile, `http`
  (`Properties/launchSettings.json`), which sets `ASPNETCORE_ENVIRONMENT=Development` and wins over the
  job's own `ASPNETCORE_ENVIRONMENT=Test`. Test mode still comes from `TestMode=true` or `--test-mode`, so the
  in-memory database and the seeding work, but `appsettings.Development.json` is loaded instead of
  `appsettings.Test.json`. Observed by starting the website both ways when change
  `add-local-observability` was implemented (design Context of the archived change); not fixed. Only the
  in-process integration tests run in the `Test` environment.

## Discrepancies

- **README stage descriptions.** `README.md` section "When the Tests Run" matches the workflow. Its other
  CI/CD and Deployment subsections still claim pipeline steps the workflow does not have: database
  migrations during deployment, post-deployment health checks, security scanning, cross-browser runs (only
  Chromium is installed), screenshots, a coverage target and an Azure DevOps build. Its claim of integration
  tests against the database has been true since change `move-database-to-azure-sql` (the database tests). The workflow (`.github/workflows/ci-cd.yml`) wins; see "Not in the workflow". Its
  hosting statements are not compared here (this wiki records no hosting setup). The archived change
  `update-about-technicalities-page` leaves the README for a separate change.
- **Stale comment.** The comment on job `deploy-mcp` in `.github/workflows/ci-cd.yml` says the browser tests
  run "only for pushes and pull requests"; the condition of job `functional-tests` runs them for pull
  requests only. The condition wins; the comment has no effect.

## Related

- [[database]]
- [[information-pages]]
- [[application-layers]]
- [[openrouter-integration]]
- [[authentication-session]]
- [[mcp-server]]
- [[oauth-authorization]]
- [[local-observability]]
