---
title: CI/CD pipeline and application startup
type: architecture
summary: What the GitHub Actions workflow really does (jobs, when each runs, the unit, MCP and architecture tests, the two Azure deployments: the website on every push to main and the MCP server only when its inputs changed) and what the website does at startup (pipeline, OAuth server, database initialization, test-mode seeding), including what is not there: migrations, a post-deploy health check, rollback, scanning.
tags: [ci, cd, pipeline, github-actions, workflow, deployment, azure, startup, program, database-initialization, migrations, test-mode, seeding, health-check, rollback, functional-tests, coverage, mcp, fiszki-mcp, deploy-mcp, artifacts, manual-run, architecture-tests, archunit]
sources:
  - .github/workflows/ci-cd.yml
  - Program.cs
  - Fiszki.Services/Services/TestDataSeeder.cs
  - test-mode.sh
  - Fiszki.csproj
  - Fiszki.sln
  - OAuth/Setup/OAuthServerSetup.cs
verified_commit: 11628f1b5a94999162997dbd1c135b024cbff87f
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

**When it runs:** on a push to any branch, on a pull request into the main branch, and on a manual
run, which has one input, `deploy_mcp`.

| Job | Runs when | What it does |
|---|---|---|
| Build | always | Restores and builds in Release; on the main branch also publishes the website and the MCP server into **separate folders** and uploads each as its own artifact |
| Unit Tests | after Build | Runs, in Release and each also when an earlier one failed, the unit test project, the MCP server test project (`Fiszki.McpServer.Tests`) and the architecture test project (`Fiszki.ArchitectureTests`, see [[application-layers]]), with TRX result files (code coverage collection only for the first two), and uploads the results; the job fails if any fails |
| Functional Tests (E2E) | pull requests and pushes to main only | Builds, installs the Playwright browser, **starts the application in test mode** in the background, waits until it answers, runs the browser tests, shows the application log if they fail, stops it and uploads the results |
| Required Status Check | after the three above | Fails if Build or Unit Tests failed; for pull requests and pushes to main also fails if Functional Tests did not succeed; for pushes to other branches it accepts skipped functional tests |
| Deploy to Azure | only for a **push to main** whose status check succeeded | Downloads the website artifact and deploys it to the Azure Web App named `Fiszki`, slot `Production`, using a publish profile stored as a repository secret |
| Detect MCP server changes | pushes and manual runs | Decides whether the MCP server must be deployed: on a manual run it copies the `deploy_mcp` input; on a push it compares the pushed commits and answers yes when `Fiszki.McpServer/`, `Fiszki.Services/`, `Fiszki.Database/`, the workflow file or the SDK and NuGet settings changed, and also when there is no usable previous commit (a new branch) |
| Deploy MCP server to Azure | on main only, when the job above said yes: after a push whose status check succeeded, or after a manual run whose build and unit tests succeeded | Downloads the MCP server artifact and deploys it to the Azure Web App `fiszki-mcp` with its own publish profile secret |

Notes:

- **Feature-branch pushes do not run the browser tests**; pull requests do.
- **The functional-test job gives the application a real AI key** taken from a repository secret, so
  generation can call the real model there, see [[openrouter-integration]]. Four repository secrets
  are used in total: the AI key, a "secrets check" value and the two Azure publish profiles (website and
  MCP server). Their values are not in the repository.
- **A manual run builds and runs the unit tests, and skips the browser tests and the website deploy**,
  because those jobs are limited to pull requests and pushes to main (the deploy to pushes only). A manual
  run on main with `deploy_mcp` set **does deploy the MCP server**, for example after its Azure settings
  changed.
- **The website deploys on every push to main; the MCP server only when something it is built from
  changed.** A change only to the website's own files (for example `Components/`) does not restart the
  MCP server.
- **A broken architecture rule stops the pipeline like a failing unit test:** the browser tests, the
  status check and both deployments all wait for the Unit Tests job.

**Not in the workflow:** a database migration step, a health check or smoke test after deployment,
an automatic rollback, a coverage report or quality gate (coverage is only collected), a security
scan, a staging environment or slot (both apps deploy straight to production), and a deployment of the
website from a manual run. The only "health" wait is the loop that waits for the test-mode application
to start. The MCP server is not started by the browser tests; its own tests host it in memory.

The website project excludes the nested projects (tests, services, database, MCP server) from its own
files, so publishing it does not copy their files into its output (`Fiszki.csproj`,
`DefaultItemExcludes`).

## Application startup

`Program.cs` does the following, in this order:

1. **Registers services:** interactive server rendering, MudBlazor, the unused cookie setup, the
   authorization services and the per-connection authentication state ([[authentication-session]]),
   the database context (PostgreSQL, or in-memory in test mode), the application services and the
   OAuth authorization server for AI hosts (`OAuth/Setup/OAuthServerSetup.cs` `AddFiszkiOAuthServer`; change
   `add-oauth-authorization-server`, not yet described in this wiki).
2. **Builds the request pipeline.** Outside the Development environment it uses the `/Error` page
   and HSTS. Always: HTTPS redirection, the OAuth pages' transport security and availability checks,
   static files, anti-forgery, the rate limiter (before authentication, for the OAuth authorization
   endpoint), authentication and authorization, the interactive components, then the OAuth endpoints
   (`OAuth/Setup/OAuthServerSetup.cs` `MapFiszkiOAuthEndpoints`).
3. **Initializes the database.**
   - **Test mode:** creates the in-memory database and **seeds sample users and flashcards** on every
     start (`Fiszki.Services/Services/TestDataSeeder.cs` `SeedAsync`).
   - **Otherwise:** only checks that the database can be reached and prints whether it could. It
     **does not apply migrations and does not create the schema**.
4. **Starts.** In test mode a failure in step 3 is ignored; otherwise an exception is rethrown and
   the application does not start. A connection that merely cannot be reached is reported by the
   check as a failure message and, as the code is written, does not stop the application (inferred
   from how the check is written; not tested).

**Test mode** is on when the environment is `Test`, the `TestMode` setting is true or the
`--test-mode` argument is given (`Program.cs` `isTestMode`). `test-mode.sh` starts the application
that way on port 5000, which is what the functional tests and the CI job rely on.

## Interactions

- **Database schema:** because neither the application nor the workflow applies migrations, the
  schema of a real database has to be created some other way (outside the repository's automation).
- **Test data:** the seeder creates the accounts and flashcards that the browser tests use; their
  details are intentionally not recorded in this wiki. It also creates 31 further active users without
  flashcards, so the [[leaderboard]] has a second page.

## Behavior worth knowing (code reading)

- A deployment to production is not preceded by a migration, and nothing checks that the deployed
  application is healthy; a failed deployment would not roll back by itself.
- The test-mode application and the production application run the same code but with different
  database providers, so behavior that depends on PostgreSQL features (such as the case-insensitive
  email column, see [[user-entity]]) is not exercised by the browser tests.

## Related

- [[information-pages]]
- [[application-layers]]
- [[openrouter-integration]]
- [[authentication-session]]
- [[mcp-server]]
