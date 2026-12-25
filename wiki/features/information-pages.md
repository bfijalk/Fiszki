---
title: Information pages
type: feature
summary: The five open information pages (Home, How to Start, Examples, About Technicalities, About Me): what each contains, that they are static text, the rules for the About Technicalities technical overview, and a claim-by-claim verdict table against the code, the workflow and the repository.
tags: [information, home, landing, how-to-start, guide, examples, samples, about, about-technicalities, technical-overview, about-me, claims, accuracy, verdicts, marketing, spaced-repetition, ci-cd, deployment, hosting, azure, architecture, layers, architecture-tests, oauth, mcp, integration-tests, monitoring, application-insights, non-disclosure]
sources:
  - Observability/TelemetrySetup.cs
  - Components/Pages/Home.razor
  - Components/Pages/HowToStart.razor
  - Components/Pages/FlashcardsExamples.razor
  - Components/Pages/AboutTechnicalities.razor
  - Components/Pages/About.razor
  - Components/Pages/Flashcards.razor
  - Components/App.razor
  - openspec/specs/about-technicalities-page/spec.md
  - Fiszki.Services/Services/GenerationService.cs
  - Fiszki.Services/Services/OpenRouter/OpenRouterChatService.cs
  - Fiszki.Services/Services/UserService.cs
  - Fiszki.Services/Services/LoginAttemptLimiter.cs
  - Fiszki.Services/Services/LeaderboardService.cs
  - Fiszki.csproj
  - Fiszki.Tests/Fiszki.Tests.csproj
  - Fiszki.FunctionalTests/Fiszki.FunctionalTests.csproj
  - Program.cs
  - Fiszki.McpServer/Program.cs
  - OAuth/Setup/OAuthServerSetup.cs
  - Components/Pages/ConnectedApps.razor
  - Components/Pages/OAuth/Consent.razor
  - .github/workflows/ci-cd.yml
  - Fiszki.FunctionalTests/Features/Navigation.feature
  - Fiszki.ArchitectureTests/LayerTests.cs
  - Fiszki.ArchitectureTests/ConventionTests.cs
  - Fiszki.Tests/Integration/FiszkiWebApplicationFactory.cs
  - Fiszki.Services/Services/UserSecretProtector.cs
  - Fiszki.Database/Fiszki.Database.csproj
  - Fiszki.DatabaseTests/SqlServerFixture.cs
verified_commit: 4ff449cb51120d79e1fba0f028fe9959aa465f9d
confidence: high
---

# Information pages

## Summary

Five pages explain and promote the application. They are open to everyone, show fixed text and
sample data, and read no data from the database. They are written by hand, so **what they say is
not derived from the code**. Home, How to Start and Examples make several statements that do not match
it, see the tables under Discrepancies. About Technicalities was rewritten by change
`update-about-technicalities-page` against its own spec; its remaining claims hold, apart from a few that
cannot be checked in the repository. Do not treat these pages as a description of what the application
does; use the feature pages of this wiki. How the pages are reached is in [[site-navigation]].

## Business rules

For analysts. Each rule says how it is backed: **Gherkin**, **unit test**, or **code only** (read
from the implementation, no automated test).

1. **Home (`/`)** is the landing page: a pitch ("AI-Powered Flashcards for Smarter Learning"), three
   benefits (AI-generated content, spaced repetition, full control), a four-step "How It Works" and
   two buttons that both open the Login page. It looks the same for logged-in users. Backed by: code
   only (`Components/Pages/Home.razor` `NavigateToLogin`).
2. **How to Start (`/how-to-start`)** is a user guide with screenshots that open in a larger view:
   creating an account and logging in, AI generation, manual creation, and managing flashcards, ending
   with two quick-start checklists. Backed by: code only (`Components/Pages/HowToStart.razor`).
3. **Examples (`/examples`)** shows **ten built-in sample flashcards** in three categories (Language
   Learning, Science & Math, History & Culture), labeled AI or Manual. Visitors can filter by category
   and flip cards. The samples are written into the page; they are **not** other users' flashcards,
   and nothing is stored. Two buttons: "Get Started" (Login page) and "Try AI Generation" (the Generate
   page, which needs a login). Backed by: code only (`Components/Pages/FlashcardsExamples.razor`
   `GetFilteredExamples`).
4. **About Technicalities (`/about-technicalities`)** is a technical overview of the application for
   technical readers. Backed by: code only (`Components/Pages/AboutTechnicalities.razor`); no test reads
   its content. Its spec, `openspec/specs/about-technicalities-page/spec.md`, requires:
   - **Open to every visitor.** Same fixed content with or without a login, browser title "About
     Technicalities - Fiszki", no user data (requirement "Page open to every visitor").
   - **Seven sections in a fixed order:** Project Overview, Technology Stack, System Architecture, CI/CD
     Pipeline, Azure Cloud Deployment, Development Practices, Quality Assurance
     (requirement "Sections of the overview"). Technology Stack has four cards: Frontend, Backend,
     AI Integration, Authorization & AI Assistants.
   - **Today's features:** AI generation, manual creation, the flashcard list with flipping, "I learned
     it" archiving with the learning progress percentage, the leaderboard with points, sign-in, and access
     from AI assistants through the MCP server; no study sessions or spaced repetition (requirement
     "Features the application has").
   - **Both applications:** the website and the MCP server share the service and data layers; the OAuth
     authorization server is part of the website; architecture tests check the layer rules (requirement
     "Both applications in the architecture").
   - **The pipeline as the workflow runs it:** build and the unit, MCP server and architecture tests on
     every run, browser tests on pull requests into main and not again after the merge, the website
     deploy after a push to main, the MCP server deploy only when its inputs changed or on request, and
     no deployment step the workflow does not perform
     (requirement "Pipeline description matches the workflow").
   - **Only backed claims:** no wrong framework version, repository pattern, AI retry logic, token cost
     optimization, security scanning or coverage gate (requirement "Only claims the application backs").
   - **No operational details:** it names the hosting services and their roles, and never plans, resource
     configuration, settings, secret names or security limits; rate limiting is mentioned without its
     values (requirement "No operational details").

   At the verified commit the page has its sections in the required order and no login requirement, and
   every claim that can be checked in the repository holds. A few hosting claims and the merge rule for
   main cannot be checked here. The claims are checked one by one in the About Technicalities table under
   Discrepancies.
5. **About Me (`/about`)** is a profile of the application's developer: professional background,
   areas of expertise and links to social profiles. It describes a person, not the product. Backed by:
   code only (`Components/Pages/About.razor`).
6. **All pages are in English** and have no data access. Backed by: code only.

## Implementation

For developers. Layers and wiring: [[application-layers]].

- **Pages:** `Components/Pages/Home.razor`, `Components/Pages/HowToStart.razor`,
  `Components/Pages/FlashcardsExamples.razor`, `Components/Pages/AboutTechnicalities.razor`,
  `Components/Pages/About.razor`. Almost all markup. None calls a service.
- **How to Start:** a small code block opens an enlarged screenshot (`_showImageModal`); the images
  are in `wwwroot/Images/Instruction/`.
- **Examples:** the ten samples are a list in the page's code block; category buttons filter it and a
  per-card flag flips it. The page shows at most ten.
- **Home:** injects the navigation manager only to send both buttons to `/login`.

### Test coverage

- **Gherkin:** only that the home page loads and shows a Login link
  (`Fiszki.FunctionalTests/Features/Navigation.feature`, scenario "Nav shows Login link when not authenticated").
- **Not tested:** the content, the screenshots, the Examples filter and flip, and the buttons. About
  Technicalities is checked by review against its spec, not by a test (design D5 of the archived change
  `update-about-technicalities-page`); this page's verdict table is the guard against drift.
- **Drift:** any change to these pages marks this wiki page stale, because they are listed as
  sources.

## Dependencies and side effects

- Link to the real features: [[ai-flashcard-generation]], [[manual-flashcard-creation]],
  [[flashcard-list-and-filters]], [[flashcard-deletion]], [[user-registration]],
  [[user-login-and-logout]].
- The deployment and pipeline claims are checked against [[ci-cd-and-startup]].

## Discrepancies

The in-app texts of Home, How to Start and Examples disagree with the code in many places. **The code
wins** (see SCHEMA, trust hierarchy). Verdicts: **True** (matches the code), **False** (the code does not do this),
**Partly**, **Partly checkable** (the part that is in the repository holds; the rest is not in it), or
**Not checkable** (cannot be seen in the repository).

### Home

| Claim | Verdict | What the code does |
|---|---|---|
| "Built-in spaced repetition algorithm", "Study with spaced repetition" | **False** | There is no study or review screen and no scheduling code. The review-state table exists but nothing writes it, see [[learning-progress-entity]]. |
| "Create, edit, and manage your flashcards manually" | **Partly** | Create and delete work; the Edit button does nothing, see [[manual-flashcard-creation]]. |
| "Paste any text and let our AI create perfect flashcards" | **Partly** | The text is used as a topic in the prompt, not as material to extract from, see [[ai-flashcard-generation]]. |
| "Accept, edit, or reject generated cards" | **True** (accept only in bulk) | See [[ai-flashcard-generation]]. |
| "10x faster", "thousands of students" | **Not checkable** | Marketing statements. |

### How to Start

| Claim | Verdict | What the code does |
|---|---|---|
| "Click on Register in the navigation" | **False** | The menu has no Register link; registration is reached from the Login page, see [[site-navigation]]. |
| AI generation: minimum 50 characters, language, 1 to 50 cards | **True** | See [[ai-flashcard-generation]]. |
| "Longer content produces better results" | **Not checkable** | The text is capped at 5000 characters and used as a topic. |
| "Add Manual Card" to create a card | **Partly** | That button exists only when the user already has cards; with none, it is "Create Manually". |
| "Smart Filtering" by AI, Manual or all | **True** | See [[flashcard-list-and-filters]]. |
| "Click to flip between question and answer" | **True** (card view only) | See [[flashcard-list-and-filters]]. |
| "Edit Cards: modify any flashcard content" | **False** | The Edit button does nothing. |
| "Delete Cards" | **True** | See [[flashcard-deletion]]. |
| "Tagging System: organize cards with custom tags" | **Partly** | Tags can be typed and are stored, but are never shown, searched or filtered, see [[manual-flashcard-creation]]. |
| Quick start "Register, then Login" | **Partly** | Registering already logs the user in, see [[user-registration]]. |

### Examples

| Claim | Verdict | What the code does |
|---|---|---|
| "See how other users create effective flashcards" | **False** | Ten samples built into the page; no user data. |
| "Join thousands of learners" | **Not checkable** | Marketing statement. |

### About Technicalities

Checked against the page as rewritten by change `update-about-technicalities-page`. The claims the earlier
version made and this table marked false are gone: "ASP.NET Core 8", interactive learning sessions, the
Repository Pattern, Clean Architecture and CQRS labels, retry logic, token cost optimization, integration
tests against the database, coverage quality gates, migrations, health checks and rollback in the
deployment, on-demand website deployment, security scanning and performance monitoring. The earlier
hosting statements were removed as well, whether or not they were true (design D3 of the archived change);
this wiki does not say which were.

| Claim | Verdict | What the code or the repository shows |
|---|---|---|
| Purpose: "learn Polish vocabulary with AI-generated flashcards" | **True** | The generation prompt is written for Polish learners, see [[ai-flashcard-generation]]. |
| "a Blazor Server website and an MCP server"; "Both are built on .NET 10 and run on Azure" | **True** | Every project targets .NET 10 (`Fiszki.csproj`); the workflow deploys both applications to Azure App Service (`.github/workflows/ci-cd.yml` jobs `deploy` and `deploy-mcp`), see [[mcp-server]]. |
| Core features: AI generation with review, manual creation, list with filters and flipping, "I learned it" archiving with a learning progress percentage, leaderboard with points for created and learned flashcards, registration and sign-in, access from AI assistants (Claude, VS Code) through MCP | **True** | See [[ai-flashcard-generation]], [[manual-flashcard-creation]], [[flashcard-list-and-filters]], [[flashcard-archiving]], [[leaderboard]] (`Fiszki.Services/Services/LeaderboardService.cs` `LeaderboardService`), [[user-registration]], [[user-login-and-logout]], [[mcp-server]]. |
| "Responsive web design" | **Not checkable** | A design quality: the pages use the Bootstrap grid and MudBlazor; no test looks at small screens. |
| Technical goals: ".NET 10", "Layering enforced by tests", "CI/CD automation", "Azure cloud integration", "High code quality & testing" | **True** (the last is a judgment) | .NET 10 everywhere, architecture tests, the workflow and its Azure deployments, see [[ci-cd-and-startup]]. |
| Frontend: Blazor Server, ASP.NET Core 10, MudBlazor, Bootstrap 5, Bootstrap Icons, Razor Components | **True** | Interactive server rendering (`Program.cs`) and the MudBlazor package (`Fiszki.csproj`); Bootstrap 5 and the Bootstrap Icons stylesheet are loaded in `Components/App.razor`. |
| Backend: .NET 10, EF Core, Azure SQL Database, FluentValidation, BCrypt, dependency injection | **True** | Packages of the projects (the EF Core SQL Server provider in `Fiszki.Database/Fiszki.Database.csproj`, see [[database]]); passwords are hashed with BCrypt (`Fiszki.Services/Services/UserService.cs` `UserService`), see [[credential-rules]]. |
| AI integration: OpenRouter, structured JSON (JSON schema response format) | **True** | The answer is a strict JSON schema response, streamed since 2026-12-24 and read card by card. See [[openrouter-integration]]. |
| "In-memory generation jobs with progress polling" | **True** | Jobs live in memory per circuit and the Generate page reads their state every 500 ms, showing each flashcard as it arrives (since 2026-12-24). See [[generation-job-flow]]. |
| "Error Handling: A failed AI call shows an error with Try Again, never sample cards" | **True** | See [[ai-flashcard-generation]] (rules 11 and 12: a failure after some cards arrived keeps those real cards with a warning and Try Again, still never sample cards); the earlier claim "Placeholder cards when the AI call fails" was removed by change `add-account-panel-and-ai-availability` (2026-12-22), when the placeholders were removed. |
| "Own API Keys: Users can save their own OpenRouter key, stored encrypted" | **True** | The Account page saves the key encrypted with AES-256-GCM (`Fiszki.Services/Services/UserSecretProtector.cs` `Protect`), see [[account-settings]]. |
| "Token Usage: Logged for every AI response" | **True** | Each completed call logs `OpenRouterCompletionCompleted` with the model, the duration and the prompt, completion and total tokens; for the streamed answers generation uses, the usage comes from the answer's last part (`Fiszki.Services/Services/OpenRouter/OpenRouterChatService.cs` `CompleteAsync` and `StreamAsync`; see [[application-logging]]); a failed or cancelled call logs no usage. The cost stays zero, and the page no longer claims cost optimization, see [[openrouter-integration]]. |
| Authorization & AI Assistants: OpenIddict OAuth 2.1 server, authorization code flow with PKCE and consent, MCP C# SDK over Streamable HTTP, MCP Apps views, scoped read-only JWT access tokens | **True** | `OAuth/Setup/OAuthServerSetup.cs` `AddFiszkiOAuthServer` allows only the authorization code flow (PKCE required) and refresh tokens and issues unencrypted JWT access tokens; consent page `Components/Pages/OAuth/Consent.razor`; see [[oauth-authorization]] and [[mcp-server]]. |
| Architecture layers 1 to 3: components call services directly (no HTTP API), services through interfaces and DI, `Fiszki.Database` with EF Core (SQL Server), code-first migrations and fluent configuration | **True** | See [[application-layers]]. One migration exists in `Fiszki.Database/Migrations/`, but neither the application nor the workflow applies it, see [[database]] and [[ci-cd-and-startup]]. |
| Layer 4: OpenRouter HTTP errors turned into typed exceptions; a failed AI call shows an error the user can retry; without a usable key the Generate page says why and offers manual creation | **True** | `Fiszki.Services/Services/OpenRouter/OpenRouterChatService.cs` `HandleErrorResponseAsync`; see [[openrouter-integration]], [[ai-flashcard-generation]] and [[ai-generation-availability]]. |
| Layer 5: OAuth server in the website: sign-in with the Fiszki account, consent page, client metadata documents, rate-limited authorization requests, Connected apps page to disconnect | **True** | `OAuth/Setup/OAuthServerSetup.cs` `AddFiszkiOAuthServer` (rate limiter, client metadata documents); `Components/Pages/ConnectedApps.razor`; see [[oauth-authorization]] and [[connected-apps]]. The page states no limit values, as its spec requires. |
| Layer 6: the MCP server as a second application on the same services and database, read-only tools `get_leaderboard` and `get_user_flashcards`, each with an MCP App view | **True** | Both applications register the same database context and services (`Program.cs`, `Fiszki.McpServer/Program.cs`); see [[mcp-server]], [[mcp-leaderboard-tool]], [[mcp-flashcards-tool]]. |
| "Enforced Boundaries": ArchUnitNET tests run in the pipeline and fail it; components never use the database, the two applications never depend on each other, namespaces are free of cycles | **True** | `Fiszki.ArchitectureTests/LayerTests.cs` `Blazor_components_and_MCP_tools_do_not_reference_the_database`, `Website_does_not_depend_on_the_MCP_server`, `MCP_server_does_not_depend_on_the_website`, `Namespaces_are_free_of_cycles`; they run in job `unit-tests`. |
| Patterns: layered architecture verified by tests, command objects, interface-based services, DI, async/await, typed service exceptions | **True** | Commands are records in `Fiszki.Services/Commands/`; `Fiszki.ArchitectureTests/ConventionTests.cs` `Services_implement_an_interface_from_Interfaces`, `Service_exceptions_live_in_Exceptions`; see [[application-layers]]. |
| Build stage: SDK setup, restore, Release build, separate publish artifacts for the website and the MCP server (main branch) | **True** | `.github/workflows/ci-cd.yml` job `build`. |
| Unit, integration and architecture tests: xUnit service and validation tests, in-memory integration tests of both applications, MCP server tool and authorization tests, ArchUnitNET rules, coverage collection, TRX reports | **True** | Job `unit-tests`; `Fiszki.Tests/Integration/FiszkiWebApplicationFactory.cs` `FiszkiWebApplicationFactory` and `Fiszki.McpServer.Tests` host the apps in memory. Coverage is collected for the unit and MCP server test projects. |
| E2E stage: runs for pull requests into main; SpecFlow (Gherkin) scenarios driven by Playwright; test mode with an in-memory database; TRX results and application logs when a test fails | **True** | Job `functional-tests` (pull requests only); SpecFlow and Playwright packages in `Fiszki.FunctionalTests/Fiszki.FunctionalTests.csproj`. The application log is also uploaded with the results after every run. |
| Deployment: "Website deployed to Azure App Service after a push to main, once all checks pass" | **True** | Job `deploy`, since the fix of change `update-about-technicalities-page`; "all checks" are the build, the unit tests and the required status check (the browser tests already passed on the pull request), see [[ci-cd-and-startup]]. |
| "MCP server deployed only when its code, the shared layers, or the build setup changed"; "MCP server redeploy on demand from a manual run" | **True** | Jobs `changes` and `deploy-mcp`; the workflow file counts as build setup. A manual redeploy happens only for a run on main with `deploy_mcp`. |
| Trigger strategy: pull request (build, unit and architecture tests, browser tests); push to main (build, tests, deployment); other branches (build and tests); manual run (build and tests, optional MCP server redeploy) | **True** | See [[ci-cd-and-startup]], "What each kind of run does". |
| "The main branch accepts only pull requests that are up to date and passed the required checks, so the browser tests are not repeated after the merge" | **Partly checkable** | The browser tests do not run on main (job `functional-tests`). The merge rule itself is a repository setting, not in the repository; `openspec/specs/ci-cd-pipeline/spec.md` requires it (requirement "Main receives only up-to-date, tested pull requests"). |
| Testing strategy: xUnit, Moq and FluentAssertions unit tests; both applications hosted in memory; architecture tests for layer, dependency and naming rules; "Database Tests: Migrations and queries against SQL Server in a container"; Playwright E2E tests in test mode; "Coverage: Collected on every run, without a gate" | **True** | Packages in `Fiszki.Tests/Fiszki.Tests.csproj`; `Fiszki.ArchitectureTests/LayerTests.cs` and `Fiszki.ArchitectureTests/ConventionTests.cs` (naming rules such as `Interfaces_start_with_I`); `Fiszki.DatabaseTests` with Testcontainers (`Fiszki.DatabaseTests/SqlServerFixture.cs` `SqlServerFixture`, see [[database]]); job `unit-tests` runs on every run. |
| Azure App Service hosts the website and, as a separate web app, the MCP server; "Automated deployment from GitHub Actions"; "Separate deployments for the website and the MCP server" | **True** | The two deploy jobs use the App Service deploy action (`.github/workflows/ci-cd.yml` jobs `deploy` and `deploy-mcp`). |
| "Runtime: .NET 10 (LTS)" | **True** (code side) | Every project targets .NET 10, a long-term-support release. What the hosting runs is not in the repository. |
| "Transport: HTTPS only" | **Partly checkable** | The website redirects to HTTPS, and sends HSTS outside Development (`Program.cs`). The hosting side is not in the repository. |
| "SQL Database" card, "Used By: Website and MCP server" | **True** | Both applications read the connection string `FiszkiDatabase` (`Program.cs`, `Fiszki.McpServer/Program.cs`). |
| Database service "Azure SQL Database", "Automated backups", "Encrypted connections" | **Not checkable** | The connection strings are empty in the repository, and the repository does not describe how the database service is set up. The code side is SQL Server ([[database]]). Until change `move-database-to-azure-sql` (2026-12-23) the page named Azure Database for PostgreSQL. |
| "Application Insights monitoring", "Production monitoring with Application Insights" | **Not checkable** | The code has no Application Insights package or configuration, so whether monitoring is set up cannot be checked in the repository. The OpenTelemetry metrics and traces the code does have are for local development and test runs only (see [[local-observability]]); since 2026-12-23 the deployed applications can send their logs to Grafana Cloud when their logs settings are set (see [[application-logging]]). The page mentions neither. |
| "Environment-specific configuration" | **True** | `appsettings.Development.json`, `appsettings.Test.json` and the `Test` environment, see [[ci-cd-and-startup]]. |
| Development practices: spec-driven development with OpenSpec, agent-maintained project wiki, architecture rules as automated tests, async/await, logging | **True** | `openspec/`, `wiki/`, `Fiszki.ArchitectureTests`; structured log events in every area, see [[application-logging]]. |
| "Pull requests with required checks before main", "Required status checks before merging" | **Partly checkable** | The check exists (job `required-status-check`, see [[ci-cd-and-startup]]); that main requires it is a repository setting, required by the spec requirement "Main receives only up-to-date, tested pull requests". |
| "Hashed passwords and limited failed sign-ins" | **True** | BCrypt hashes (`Fiszki.Services/Services/UserService.cs` `UserService`); failed sign-ins are limited (`Fiszki.Services/Services/LoginAttemptLimiter.cs` `LoginAttemptLimiter`), see [[login-throttling]]. |
| "OAuth 2.1 with PKCE and read-only scopes for AI assistants" | **True** | See [[oauth-authorization]] and [[mcp-server]]. |
| Quality assurance: unit tests, integration tests of both applications, architecture tests, "Browser tests on every pull request" | **True** | Jobs `unit-tests` and `functional-tests`. |

## Related

- [[database]]
- [[site-navigation]]
- [[ci-cd-and-startup]]
- [[ai-flashcard-generation]]
- [[manual-flashcard-creation]]
- [[flashcard-list-and-filters]]
- [[application-layers]]
- [[mcp-server]]
- [[oauth-authorization]]
- [[glossary]]
