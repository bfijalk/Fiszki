# Wiki Log

Append-only. Never edit or remove existing entries.

Entry format: `## [YYYY-MM-DD] <operation> | <title>` where operation is one of
`bootstrap`, `ingest`, `query`, `lint`. Follow with a short body: pages created or
updated, discrepancies found, unverified claims.

Useful: `grep "^## \[" wiki/log.md | tail -5`

## [2026-11-20] bootstrap | Wiki skeleton created

Created directory layout, `index.md`, `log.md`, `glossary.md`, `SCHEMA.md` and page
templates. No feature pages yet.

## [2026-11-20] ingest | Flashcard deletion (cold start)

Created: features/flashcard-deletion, business-rules/flashcard-ownership,
architecture/application-layers, data-model/flashcard-entity,
data-model/learning-progress-entity. Updated: glossary (11 terms), index.

Verified against commit 5d1568b. Sources: FlashcardDeletion.feature, Flashcards.razor,
FlashcardService, entity configurations, unit tests. The historical .ai notes were used as a
hint only.

Discrepancies (code wins): the old API plan describes `DELETE /flashcards/{id}` and a batch
delete endpoint, but the code has no HTTP API and no batch delete; the old UI plan says
MudBlazor dialogs and server-side paging, but the Flashcards page uses a Bootstrap dialog and
loads up to 100 flashcards.

Unverified claims: none. Findings worth a follow-up: the Gherkin step "the flashcard should be
deleted" does not assert that the flashcard disappeared; the Cancel path, error handling and
counters have no automated test; a filtered empty list shows "No flashcards yet" and hides the
filter controls.

## [2026-11-23] ingest | AI flashcard generation (cold start)

Created: features/ai-flashcard-generation, architecture/openrouter-integration,
architecture/generation-job-flow. Updated: data-model/flashcard-entity,
business-rules/flashcard-ownership, architecture/application-layers, glossary (8 terms), index.

Verified against commit 5367383. Sources: the generation Gherkin scenario, the Generate page and
its components, GenerationService, the OpenRouter client, validators, unit tests, CI workflow and
settings files. The historical .ai notes were used as a hint only.

Discrepancies (code wins): source text limits (notes say 1000 to 10000, code 50 to 5000); AI
failure (notes say an error is shown, code falls back to placeholder cards and reports success);
user counters (notes say they are updated, no code does it); source text in logs (notes say it is
excluded, code logs it); a generation HTTP API (none exists); OpenRouter client scope (notes
describe streaming, retries and a rate limiter, code has none of them); the About page's "retry
logic"; README's OpenRouter__BaseUrl (code reads BaseUri).

Unverified claims: none. Two statements are inferences and are labeled as such: the Generate page
cannot create its service without an API key, and a 2000-token cap may cut off large requests.
TestConstants.cs has uncommitted changes in the repository but not in the cited constant, so it
is not listed as a source.

Findings worth a follow-up: no accept action for a single proposal; Example and Notes are not
saved; the "leave without saving" warning is not wired; page cancel does not cancel the job; the
page uses none of the job's error text; SemaphoreRateLimiter and four options are unused; no test
covers saving through the UI, the prompt or the real OpenRouter client.

## [2026-11-23] ingest | Manual flashcard creation (cold start)

Created: features/manual-flashcard-creation, business-rules/flashcard-content-limits. Updated:
features/ai-flashcard-generation (corrected a test-coverage statement), data-model/flashcard-entity,
glossary (5 terms), index.

Verified against commit 5367383. Sources: the manual creation and AI creation Gherkin scenarios,
the Flashcards page, FlashcardService, commands and validators, unit and validator tests, step
definitions and page object.

Correction: ai-flashcard-generation said saving through the UI was untested; FlashcardCreation.feature
does click Save Selected, but its checks pass when nothing was saved (empty or seeded collection,
no-op steps), so the conclusion stands with a more precise explanation.

Discrepancies (code wins): limits (notes say 2000 for question and answer and 40 per tag; code
1000, 2000 and 50); a learning-progress record on manual create (none is created); editing (notes
describe PUT or PATCH and an edit dialog; the service has the update, no screen); client-side
validation (notes say forms mirror the limits; the dialog does not); per-proposal accept (notes
say yes; the code accepts only in bulk). Findings worth a follow-up: the Edit button does nothing and the service update has no screen; tags are stored but
shown and filtered nowhere; the dialog shows only "Validation failed" for over-long text; limits
differ between manual create (1000, 2000), AI save (500, 500) and update; the AI-saved text is not
trimmed; no test covers lengths, the update validator or a successful update.

## [2026-11-23] ingest | Registration, login, logout and the User entity (cold start)

Created: features/user-registration, features/user-login-and-logout,
business-rules/credential-rules, data-model/user-entity, architecture/authentication-session.
Updated: architecture/application-layers, glossary (9 terms), index.

Verified against commit 5367383. Sources: the register and login Gherkin scenarios, the Register,
Login and Logout pages, the menu and routes, UserService, CustomAuthStateProvider, validators,
entity, configuration and migration, unit and validator tests, step definitions. The historical
.ai notes were used as a hint only. No passwords or test account data were recorded.
RegisterPage.cs has uncommitted changes in the repository and is not listed as a source.

Discrepancies (code wins): password policy (notes: 8 characters with upper, lower and digit; code:
3 characters and a digit); email format at registration (notes: required; code: not checked);
hashing (notes: Argon2id; code: BCrypt); tokens and HTTP endpoints for register and login (none
exist; login is kept in memory per connection); database plan (enum role type with lower-case
values, snake_case columns and database defaults; code uses text roles, PascalCase columns and no
defaults).

Unverified claims: none. Two statements depend on framework behavior and are labeled: the exact
default "not authorized" text, and how long a dropped connection keeps the login.

Findings worth a follow-up: the password-mismatch message does not block registration; an account
registered with a non-email value can never sign in; the registration page trims the password but
login does not; inactive accounts see "Invalid credentials"; roles, the active flag and the
counters have no effect or are never changed; cookie authentication is configured but unused; the
registration page logs the typed email to the server console; no scenario covers a successful
registration, logout or page protection.

## [2026-11-23] ingest | Flashcard list, counters and filters (cold start)

Created: features/flashcard-list-and-filters. Updated: features/flashcard-deletion and
features/manual-flashcard-creation (links), glossary (6 terms), index.

Verified against commit 5367383. Sources: the Flashcards page, FlashcardService list and get,
the DTO, the UI Gherkin scenarios, step definitions, page object, test-user hooks and the page's
stylesheet. The historical .ai notes were used as a hint only. No test account data was recorded.

Discrepancies (code wins): listing (notes describe paging with a page size, sorting, text search
and tag and source filters on the server; the page loads the 100 newest cards and filters by source
only, in the browser session); UI (notes describe server-side pagination with a table component; the
page uses plain Bootstrap markup); single-card fetch (exists in the service, no screen uses it).

Unverified claims: none. Two statements are labeled: the date is expected in the server's time
zone (inferred from server-side rendering), and whether the stylesheet link with the Razor Pages
tilde form loads was not checked.

Findings worth a follow-up: a filter that matches nothing hides the counters, so it cannot be
cleared without a reload; counters undercount with more than 100 cards and older cards cannot be
reached; no active scenario clicks a filter and the filter steps would assert almost nothing; the
flip scenario is switched off; the page cannot search, sort, page or show tags.

## [2026-11-23] ingest | Navigation, information pages and CI/CD (cold start)

Created: features/site-navigation, features/information-pages, architecture/ci-cd-and-startup.
Updated: features/user-login-and-logout (menu label), architecture/application-layers, glossary
(8 terms), index.

Verified against commit 5367383. Sources: the menu, layout, routes, app shell, the five information
pages, the error page, Program.cs, the CI workflow, the navigation scenario and step definitions.
The historical .ai notes were used as a hint only. The About Me page is described generically; no
personal data and no secret values were recorded.

Discrepancies (code wins): redirect to login (notes say yes; the code shows a default message);
component library (notes say MudBlazor everywhere; the menu and several pages use Bootstrap); error
handling (notes describe an error boundary and toasts; the code has neither). In-app texts versus
code, recorded as a verdict table on information-pages: spaced repetition and study sessions,
progress tracking, flashcard editing, tags, "Register in the navigation", examples from other users,
retry logic, token cost management, repository pattern, database migration, health check and rollback
in deployment, manual-run deployment, Application Insights, security scanning, "ASP.NET Core 8".

Unverified claims: none. Cloud settings named on the About Technicalities page (scaling,
certificates, private endpoint, backups, custom domain, zero-downtime) are marked not checkable
because they are not in the repository.

Findings worth a follow-up: the About page text overstates the product in many places; a leftover
"About" link in every page's top bar opens external documentation; the error page shows developer
text to end users; there is no Register link in the menu; the deployment has no migration step, health
check or rollback; the navigation has one test.

## [2026-11-23] ingest | Archive of bootstrap-llm-wiki and five document-*-in-wiki changes

Mode: after archive. Six OpenSpec changes were archived on 2026-11-23: `bootstrap-llm-wiki` (synced
five new main specs: wiki-ingest, wiki-lint, wiki-query, wiki-search, wiki-structure) and the five
`document-*-in-wiki` changes (documentation only, no delta specs).

Result: no pages needed an update. The archived changes touched only `wiki/`, `openspec/`, the wiki
skills and `CLAUDE.md`, and no page lists any of those as a source. All pages stay verified against
their existing commit; lint reports 0 errors and 0 stale pages.

Pages created: none. Pages updated: none. New discrepancies: none. Unverified claims: none.

## [2026-11-23] ingest | Archive of add-leaderboard and reorder-nav-menu

Mode: after archive. Two OpenSpec changes were archived together on 2026-11-23 and synced two new main specs:
`leaderboard` (from `add-leaderboard`) and `site-navigation` (from `reorder-nav-menu`). The code of both is on
`main` (PR #27 and #28); the archive commit is `cdf3374`.

Pages created: `features/leaderboard.md` (rules 1-14: access, points, ordering and tie-break, masked emails,
pagination, banner, loading and errors; implementation; test coverage).

Pages updated: `features/site-navigation.md` (menu order, separators, three protected pages, new Navigation
scenarios, renumbered layout rules), `architecture/authentication-session.md`, `features/user-login-and-logout.md`,
`glossary.md` (leaderboard, points, rival, masked email, menu separator), `architecture/application-layers.md`,
`architecture/ci-cd-and-startup.md` (31 extra seeded users), `data-model/user-entity.md`,
`data-model/flashcard-entity.md`, `business-rules/flashcard-ownership.md`, `features/flashcard-deletion.md`,
`features/manual-flashcard-creation.md`, `features/ai-flashcard-generation.md`, and `index.md`. Reviewed with no text
change, `verified_commit` refreshed: `data-model/learning-progress-entity.md`, `architecture/generation-job-flow.md`,
`architecture/openrouter-integration.md`, `features/information-pages.md`.

Discrepancies recorded: the archived design says to mask "the first two characters (fewer if shorter)" while the code
never shows a local part in full; the banner wording for users with 0 points says the rival "reached" the same points.

Unverified: how the ranking query behaves on PostgreSQL (all tests use the in-memory provider), and the loading and error
states of the leaderboard page (no test fails the service). The leaderboard page is therefore `confidence: medium`.

## [2026-11-24] ingest | Archive of add-flashcard-archiving

Mode: after archive. The OpenSpec change `add-flashcard-archiving` was archived on 2026-11-24 to
`openspec/changes/archive/2026-11-24-add-flashcard-archiving` and synced two main specs: a new `flashcard-archiving` and a
modified `leaderboard` (one requirement renamed, four modified). The code is on `main` (PR #30, commit `fd1cb20`).
The synced specs and this wiki update are not committed yet.

Pages created: `features/flashcard-archiving.md` (rules 1-14: the "I learned it" button and confirmation, archive and
restore, the Archived view, deleting an archived card, learning progress rounded down, counters that include archived
cards, the empty-state rule, errors, points; implementation; tests).

Pages updated: `features/leaderboard.md` (points = flashcards + 3 per archived, new columns and learning progress, tie-break by
the latest creation or archiving, banner with own numbers and new wording, 11 scenarios, stale-purpose discrepancy),
`features/flashcard-list-and-filters.md` (active list only, counters from a database count and including archived cards, the
progress bar and view switch, the empty state only without any flashcards, the stuck-filter behavior gone),
`features/flashcard-deletion.md` (archived cards, effect on progress and points, the new test ids),
`data-model/flashcard-entity.md` (`ArchivedAt` / `archived_at`, archive and restore lifecycle, migration),
`data-model/learning-progress-entity.md` (clarifies it is not the percentage), `business-rules/flashcard-ownership.md`,
`features/manual-flashcard-creation.md`, `features/information-pages.md` (the "Progress tracking" claim is now mostly false
instead of false), `glossary.md`, and `index.md`. Reviewed with no text change, `verified_commit` refreshed:
`architecture/application-layers.md`, `architecture/authentication-session.md`, `business-rules/flashcard-content-limits.md`,
`data-model/user-entity.md`, `features/ai-flashcard-generation.md`, `features/site-navigation.md`,
`features/user-login-and-logout.md`.

Discrepancies recorded: the main `leaderboard` spec keeps a stale Purpose ("by the number of flashcards they own"); the product
word "learning progress" collides with the unused spaced-repetition `LearningProgress` entity; the spec does not say that the
AI/Manual filter survives switching between the Active and Archived views (the code keeps it).

Unverified: the ranking and archive queries on PostgreSQL are covered by no automated test (they were run once by hand against
PostgreSQL 14 with a throwaway program that is not in the repository), the error states of archive and restore, and the 100-card
cap of the Archived view. `leaderboard.md` and `flashcard-archiving.md` are `confidence: medium` because they cite
`openspec/specs/` files that are not committed yet.

## [2026-12-11] ingest | Archive of add-mcp-server

After-archive ingest for `openspec/changes/archive/2026-12-11-add-mcp-server` (PRs #34 and #35: the MCP server
`Fiszki.McpServer` with the tools `get_leaderboard` and `get_user_flashcards`, an MCP App view per tool, schema-checked
structured content, the optional email, and the conditional `fiszki-mcp` deploy). Main specs created by the archive:
`openspec/specs/mcp-server`, `mcp-leaderboard-tool`, `mcp-flashcards-tool`. The change was archived with 2 open tasks
(7.2: CI not yet seen answering `mcp=false`; 7.3: manual checks of the views in VS Code and Claude Desktop).

Pages created: `architecture/mcp-server.md` (protected resource, caller and scope checks, read-only tools, generic error,
structured content with nulls kept, views, configuration, deployment), `features/mcp-leaderboard-tool.md`,
`features/mcp-flashcards-tool.md`.

Pages updated: `architecture/application-layers.md` (corrected: the website now has HTTP endpoints, all of them OAuth;
the MCP server as a second host; `IUserFlashcardsService` and the login limiter in DI), `architecture/ci-cd-and-startup.md`
(seven jobs, separate artifacts, MCP tests in the unit-test job, change detection and `deploy-mcp`, `deploy_mcp` manual
input, four secrets, no staging, `DefaultItemExcludes`, OAuth registration and middleware at startup),
`business-rules/flashcard-ownership.md` (the administrator read-only exception through MCP), `data-model/user-entity.md`
(the role now matters in the MCP flashcards tool; the MCP server reads `IsActive`), `features/leaderboard.md` (MCP access;
confidence back to high now that its spec is committed), `features/information-pages.md` (the "Manual Dispatch" claim is
now mostly false), `glossary.md` (MCP terms, administrator, scope, access token; corrected Role, Navigation menu and
Deployment), `index.md`. Reviewed with no text change, `verified_commit` refreshed: `architecture/generation-job-flow.md`,
`architecture/openrouter-integration.md`, `features/ai-flashcard-generation.md`.

Partly updated, `verified_commit` deliberately **not** refreshed: `architecture/authentication-session.md` (only the
"roles do nothing" sentence was corrected; its other drift comes from change `add-oauth-authorization-server`, which
may now use the cookie setup the page calls unused, and is left for that change's ingest).

Discrepancies recorded: none new.

Unverified: how MCP hosts actually render the two views (task 7.3, by hand); the leaderboard view was only rendered in
headless Chrome with a mock host. The three new pages are `confidence: medium` because they cite `openspec/specs/mcp-*`
files that are not committed yet.

## [2026-12-12] ingest | Architecture tests and the fixes they drove

Incremental ingest after commits `7fe300b` (new `Fiszki.ArchitectureTests` project: ArchUnitNET layer and
convention rules, run in the CI unit-test job) and `11628f1` (the four violations those rules found, fixed:
the MCP server checks the active user through `IUserService.IsActiveAsync` instead of querying the database;
`CustomAuthStateProvider` moved from `Fiszki.Services` to the website's `Authentication/` with the new
`IUserSession` that pages inject instead of casting; the `Fiszki.OAuth` namespace cycle removed by moving the
endpoint paths to `OAuth/OAuthPaths.cs` and `OAuthServerSetup` to `OAuth/Setup/`). Branch
`add-architecture-tests`, not merged yet.

Pages updated: `architecture/application-layers.md` (new section "Enforced layer rules"; login state now part
of the website; new OAuth paths), `architecture/ci-cd-and-startup.md` (the architecture test step in the Unit
Tests job and its effect on the pipeline; new OAuth paths), `architecture/mcp-server.md` (the caller check goes
through `IUserService`; no server code queries the database, enforced by a test; confidence back to high now
that `openspec/specs/mcp-server` is committed), `data-model/user-entity.md` (`IsActive` is also read by the
OAuth endpoints; corrected: `GetByIdAsync` is used by the OAuth endpoints, not only by tests, which was already
true since change `add-oauth-authorization-server`), `features/information-pages.md` (new verdicts for the
"System Architecture" layers, true, and "Clean Architecture", partly; the integration-test and quality-gate
verdicts made precise), `glossary.md` (new term "Architecture tests"; "Authentication state" gains
`IUserSession`), `index.md`. Reviewed with no text change, `verified_commit` refreshed:
`architecture/openrouter-integration.md`, `features/ai-flashcard-generation.md`, `features/leaderboard.md`,
`features/mcp-flashcards-tool.md` and `features/mcp-leaderboard-tool.md` (both back to confidence high, their
specs being committed).

Partly updated, `verified_commit` deliberately **not** refreshed, because their other drift comes from change
`add-oauth-authorization-server` and is left for that change's ingest: `architecture/authentication-session.md`
(provider location, `IUserSession`, the registration of one object for both views, the new integration tests),
`features/user-login-and-logout.md` and `features/user-registration.md` (the pages call `IUserSession`). Not
touched, stale only through that change: `business-rules/credential-rules.md`, `features/site-navigation.md`
(both still accurate for this ingest's changes), `features/flashcard-archiving.md`, `features/flashcard-deletion.md`,
`features/flashcard-list-and-filters.md`.

Discrepancies recorded: none new.

Unverified: nothing new. The login and registration flows after the move to `IUserSession` were checked by the
integration tests and a test-mode smoke run of `/login`, `/register` and `/logout`; the browser tests were not run
locally.

## [2026-12-13] ingest | Archive of add-oauth-authorization-server, fix-register-input-before-interactive, run-functional-tests-only-on-pull-requests and update-about-technicalities-page

After-archive ingest for four changes archived on 2026-12-13, verified against `6b7a568` (main after PR #40).
New main specs: `oauth-authorization`, `login-throttling`, `connected-apps`, `user-registration`,
`ci-cd-pipeline`, `about-technicalities-page`; `site-navigation` modified (Connected apps in the menu). The
OAuth, sign-in limit and Connected apps specs name code constants instead of threshold values, by the user's
decision, and the wiki follows the same rule: no hosting, Azure configuration or security threshold details.
This is also the ingest that earlier entries left the `add-oauth-authorization-server` drift for.

Pages created: `features/oauth-authorization.md`, `features/connected-apps.md`,
`business-rules/login-throttling.md`.

Pages updated: `architecture/authentication-session.md` (corrected: a direct visit to a protected page is
redirected to `/login` by the cookie setup the page called unused; the separate OAuth sign-in cookie),
`features/user-login-and-logout.md` (corrected: there is a temporary block after too many failed attempts;
the redirect; the website login and the OAuth sign-in are separate), `business-rules/credential-rules.md`
(the OAuth sign-in column and the limit), `data-model/user-entity.md` (how OAuth authorizations and tokens
refer to a user), `features/site-navigation.md` (Connected apps, the menu-less OAuth pages; the old "redirect
to login" discrepancy resolved), `features/user-registration.md` (the form disabled until the page is ready),
`architecture/ci-cd-and-startup.md` (browser tests on pull requests only, the event-based status check, the
`!cancelled()` fix of the website deploy, manual runs, the main-merge rule; app, slot and secret names
removed), `features/information-pages.md` (About Technicalities rules and a rebuilt verdict table; claims about
hosting that the repository cannot show are marked not checkable), `architecture/mcp-server.md` (deployment at
service level, app name and address removed), `architecture/openrouter-integration.md` and
`features/ai-flashcard-generation.md` (the About page's "retry logic" discrepancy resolved),
`architecture/application-layers.md` (links to the new pages), `features/mcp-leaderboard-tool.md` (the server
address replaced by a pointer to README.md), `glossary.md` (OAuth, consent, sign-in block,
page ready, protected page, functional tests, main-merge rule, manual run; corrected Registration, Login,
Active account, Required status check, Deployment, MCP server, Information pages), `index.md`. Reviewed with
only the frontmatter refreshed: `features/flashcard-archiving.md` (confidence back to high, its spec being
committed), `features/flashcard-deletion.md`, `features/flashcard-list-and-filters.md`, `features/leaderboard.md`,
`features/mcp-flashcards-tool.md`.

Discrepancies recorded: `oauth-authorization` (the spec says sign-in is required for every authorization, but
the OAuth sign-in cookie lets the same browser skip it for a short time); `authentication-session` (comments in
`Program.cs` call the cookie setup unused, but its redirect works); `ci-cd-and-startup` (README CI and
Deployment subsections still describe steps the workflow does not have; a stale comment on the `deploy-mcp`
job). Resolved: the About Technicalities "retry logic" claim; the site-navigation "redirect to login" one.

Unverified: behavior with real MCP hosts; `prompt=none` answers; a `client_id` claim in access tokens; the
blocking message on the OAuth sign-in page and failures on both sign-in pages adding up (true by construction,
no test); the hosting claims of About Technicalities and the main-merge rule, which live outside the
repository. Pages citing the six new specs are `confidence: medium` until the specs are committed.

## [2026-12-22] ingest | Archive of add-local-observability

After archiving change `add-local-observability` (spec `observability` synced, change moved to
`openspec/changes/archive/2026-12-22-add-local-observability`). Verified against commit `da311f2`.

Created: `architecture/local-observability.md` (metrics at `/metrics` and traces over OTLP in the Development
and Test environments only; the OTLP endpoint as the tracing switch, set by the `http-telemetry` launch
profiles and `test-mode.sh`; what the metrics and spans contain and leave out; the local Prometheus, Tempo and
Grafana stack in `monitoring/` and the Fiszki dashboard).

Updated: `architecture/application-layers.md` (`/metrics` in development and test, one telemetry setup per
host, and the outbound calls corrected: OpenRouter, OAuth client metadata documents and the local trace
export, not OpenRouter alone), `architecture/mcp-server.md` (`/metrics` without a token in development and
test, MCP spans with method and tool name, the `http-telemetry` profile), `architecture/ci-cd-and-startup.md`
(telemetry at startup and `/metrics` in the pipeline, `test-mode.sh` exporting the OTLP endpoint, the
`monitoring/` folder excluded from the website build, and the finding that `test-mode.sh` and the CI job run
the website in the Development environment because `dotnet run` takes `--environment` as its own option;
confidence back to high, its spec being committed), `features/information-pages.md` (the Application Insights
row notes that the code's OpenTelemetry is local only), `glossary.md` (local observability, metrics, trace,
monitoring stack, OTLP endpoint, Fiszki dashboard; Test mode corrected), `index.md`. Reviewed with only the
frontmatter refreshed: `architecture/authentication-session.md`, `features/user-login-and-logout.md`,
`architecture/openrouter-integration.md`, `data-model/user-entity.md`, `features/ai-flashcard-generation.md`,
`features/mcp-flashcards-tool.md`; and, with confidence back to high because the specs they cite were
committed in pull request #41, `features/connected-apps.md`, `features/oauth-authorization.md` and
`features/site-navigation.md`.

Discrepancies: none new.

Unverified: an OpenRouter call nested under the Blazor click that generated flashcards (spec requirement
"What a trace shows"); no OpenRouter key was available, the same nesting was observed for SQL spans under a
click and for an outgoing call under a request. Still stale and outside this change:
`business-rules/credential-rules.md`, `business-rules/login-throttling.md`, `features/user-registration.md`
(their specs were committed in pull request #41); an incremental ingest refreshes them.

## [2026-12-22] ingest | add-account-panel-and-ai-availability (after archive)

After archiving change `add-account-panel-and-ai-availability` (pull request #44; delta specs synced into
`openspec/specs/`, change moved to `openspec/changes/archive/2026-12-22-add-account-panel-and-ai-availability`).
Verified against commit `ce5f4d7`.

Created: `features/account-settings.md` (the Account page: read-only email, the user's own OpenRouter key
checked before saving, stored with AES-256-GCM and shown shortened, the encryption key and its temporary form in
Development and test mode, the password change with the shared failed-attempt limit and "Also disconnect all
connected apps"), `business-rules/ai-generation-availability.md` (own key before the application's key with no
silent fallback, the key states and the key check, the cache, refusals updating the state, the texts of the
Generate and Flashcards pages, the website working without any key, the fake model of test mode).

Updated: `features/ai-flashcard-generation.md` (placeholder cards removed: rule 9 rewritten, new rules 22 and 23
on availability and the way to manual creation, the generator classes, tests, the resolved discrepancy on AI
errors), `architecture/openrouter-integration.md` (key per request, the key check, 401/402/403 mapping, new
settings, the client created without a key, the typed-client registration that is not used),
`architecture/generation-job-flow.md` (availability check and key before the job, failure kinds),
`data-model/user-entity.md` (two new columns; users now changed from the Account page),
`business-rules/credential-rules.md` (password change column, the shared password rule),
`business-rules/login-throttling.md` (the current-password check shares the limit),
`features/connected-apps.md` (disconnect all on password change), `features/site-navigation.md` (Account in the
menu, five protected pages), `features/flashcard-list-and-filters.md` (disabled generate buttons, `?create=manual`),
`features/manual-flashcard-creation.md` (the way from Generate), `features/information-pages.md` (About
Technicalities claims), `features/leaderboard.md`, `features/user-login-and-logout.md`,
`features/user-registration.md`, `architecture/application-layers.md`, `architecture/authentication-session.md`,
`architecture/ci-cd-and-startup.md`, `architecture/local-observability.md`, `architecture/mcp-server.md`,
`glossary.md` (own key, application key, key state, fake model, Account page, encryption key, password change;
placeholder proposals marked removed), `index.md`. Reviewed with only the frontmatter refreshed:
`business-rules/flashcard-content-limits.md`, `business-rules/flashcard-ownership.md`,
`data-model/flashcard-entity.md`, `data-model/learning-progress-entity.md`, `features/flashcard-archiving.md`,
`features/flashcard-deletion.md`, `features/mcp-flashcards-tool.md`, `features/oauth-authorization.md`.
Seven pages list a synced spec that is not committed yet and stay at confidence medium until it is.

Discrepancies: `docs/TEST_SELECTORS.md` does not list `nav-account` (noted on `features/site-navigation.md`).
Resolved: the generation page's discrepancy "Behavior on AI errors" (the code now shows an error, as the
historical requirements asked).

Unverified: the typed-client registration of the OpenRouter client (the container builds it with the default
`HttpClient`) is code reading only; generation against the real model was checked only by the CI run of pull
request #44.

## [2026-12-23] ingest | add-log-export and add-application-logging

After archive of changes `add-log-export` and `add-application-logging` (both archived on 2026-12-23, specs
synced into `openspec/specs/observability/spec.md`), against commit 093e88a. Created:
`architecture/application-logging.md` (log events and their catalog by area, what a log may contain, users by
account id and masked email, library levels, the logs endpoint switch in any environment, Loki locally and
Grafana Cloud for the deployed applications, the exporter's ignored signal settings, the event name attribute
Loki needs). Updated: `architecture/local-observability.md` (logs to Loki, the logs endpoint, Loki in the stack,
trace-to-logs and logs-to-trace links, the Logs row, port 5000 taken by AirPlay), `architecture/openrouter-integration.md`
(error bodies and answers no longer logged or in exception messages, call events), `architecture/generation-job-flow.md`
(a cancel before the job starts is kept, generation events), `architecture/ci-cd-and-startup.md` (startup events
instead of `[Startup]` console lines, both endpoints in `test-mode.sh`), `architecture/mcp-server.md` (logs),
`features/ai-flashcard-generation.md` (the source text is no longer logged), `features/user-registration.md` and
`business-rules/credential-rules.md` (the new duplicate-address message), `business-rules/flashcard-ownership.md`
(administrator reads and refused lookups logged), `features/account-settings.md`, `features/information-pages.md`
(About Technicalities claims on logging and token usage), `business-rules/ai-generation-availability.md`,
`business-rules/login-throttling.md`, logging notes on `features/user-login-and-logout.md`,
`features/oauth-authorization.md`, `features/connected-apps.md`, `features/flashcard-archiving.md`,
`features/flashcard-deletion.md`, `features/manual-flashcard-creation.md`, `features/flashcard-list-and-filters.md`,
`features/leaderboard.md`, `features/mcp-flashcards-tool.md`, `features/mcp-leaderboard-tool.md`, `glossary.md`
(log event, logs endpoint, masked email in logs; Loki in the monitoring stack) and `index.md`. Reviewed with only
the frontmatter refreshed: `architecture/application-layers.md`, `architecture/authentication-session.md`,
`business-rules/flashcard-content-limits.md`, `data-model/flashcard-entity.md`, `data-model/learning-progress-entity.md`,
`data-model/user-entity.md`, `features/site-navigation.md`. The wiki already held uncommitted edits from the archive
of `add-account-panel-and-ai-availability`; they were kept, and pages listing its uncommitted specs stay at
confidence medium.

Discrepancies: none new.

Unverified: whether the deployed applications' logs reach Grafana Cloud (task 6.1 of `add-log-export`, open until
the deployed applications get their logs settings); stated on `architecture/application-logging.md` as configuration,
not as observed behavior.

## [2026-12-23] ingest | Specs of add-account-panel-and-ai-availability committed

Commit c01deaa committed the specs that seven pages cite (`openspec/specs/account-settings`,
`ai-generation-availability`, `login-throttling` and `site-navigation`), unchanged from the working tree the pages
were verified against. Reviewed with only the frontmatter refreshed, verified against c01deaa and back to
confidence high: `business-rules/ai-generation-availability.md`, `business-rules/credential-rules.md`,
`business-rules/login-throttling.md`, `features/account-settings.md`, `features/ai-flashcard-generation.md`,
`features/connected-apps.md`, `features/site-navigation.md`. No page created; no discrepancy found; nothing
unverified.


## [2026-12-23] ingest | move-database-to-azure-sql (after archive)

After the archive of `move-database-to-azure-sql` (specs synced into `openspec/specs/observability`, `ci-cd-pipeline`
and `user-registration`), verified against 859cc48. The change moved both applications from PostgreSQL (Npgsql) to SQL
Server (Azure SQL Database when deployed). It replaced the five migrations with one `InitialCreate` and one idempotent
script, moved the database check after the start, and added the Testcontainers database tests and a local SQL Server
compose file.

Created: `architecture/database.md`. It covers the provider and retries, the model conventions (UTC dates,
case-insensitive email collation, tags as JSON, the `ClientCascade` foreign key), the migration and its script
(`QUOTED_IDENTIFIER`), the start check, the local server and the database tests.

Updated:
- `architecture/application-layers.md`: provider and diagram.
- `architecture/ci-cd-and-startup.md`: the database tests in the Unit Tests job, startup without waiting for the
  database, the website's exclusions, and the README discrepancy, whose database integration tests claim is true now.
- `architecture/local-observability.md`: SqlClient spans replace the `NpgsqlSource` reference.
- `architecture/application-logging.md`: no `Npgsql` level; the startup events come from the background check.
- `architecture/mcp-server.md`: provider and start check.
- `data-model/user-entity.md`: SQL Server types, collation instead of `citext`, sources.
- `data-model/flashcard-entity.md`: types, tags as JSON, the migration.
- `data-model/learning-progress-entity.md`: `ClientCascade`.
- `features/flashcard-archiving.md` and `features/leaderboard.md`: the queries are tested on SQL Server now, which
  closes the "run once by hand on PostgreSQL" gaps.
- `features/oauth-authorization.md`: the seeder as a background service, the OpenIddict tables in the single
  migration, and the database tests of the store.
- `features/user-registration.md` and `business-rules/credential-rules.md`: the new requirement "One account per
  email address, whatever its letter case" and its tests.
- `features/information-pages.md`: the About Technicalities claims now name Azure SQL Database and the database
  tests.
- `features/account-settings.md`: the schema script.
- `features/flashcard-deletion.md`: the cascade test.
- `glossary.md`: Database, Schema script, Database start check, Database tests; the Test mode and Cascade delete
  rows.
- `index.md`.

Reviewed with only the frontmatter refreshed: `architecture/authentication-session.md`,
`architecture/openrouter-integration.md`, `business-rules/ai-generation-availability.md`,
`features/ai-flashcard-generation.md`, `features/connected-apps.md`, `features/flashcard-list-and-filters.md`,
`features/manual-flashcard-creation.md`, `features/mcp-flashcards-tool.md`, `features/site-navigation.md` and
`features/user-login-and-logout.md`.

Lint before: 20 errors (sources and code references to the removed migrations and scripts, and to `NpgsqlSource`)
and 26 stale pages. Lint after: 0 errors; 17 warnings, all `discrepancy-open`, as before.

Discrepancies: none new. One existing discrepancy on `architecture/ci-cd-and-startup.md` narrowed: the README's
database integration tests claim is now true.

Unverified: nothing new. How the deployed database is set up is deliberately not recorded in the wiki.

## [2026-12-23] ingest | Browser test steps wait for the create dialog

Commit efcfb73 changed the Flashcards page object and the steps "I should see the create card modal", "the create
card modal should be closed" and "the create card form should be blank" so they wait for the dialog and for the
address instead of reading them once. The application did not change. Reviewed with only the frontmatter refreshed,
because the pages describe the behavior, not how the steps wait: `features/ai-flashcard-generation.md`,
`features/flashcard-archiving.md`, `features/flashcard-deletion.md`, `features/flashcard-list-and-filters.md`,
`features/manual-flashcard-creation.md`. No page created; no discrepancy found; nothing unverified.

## [2026-12-24] ingest | refresh-generate-page-with-live-progress (after archive)

After archiving change `refresh-generate-page-with-live-progress` (merged as 4ff449c, PR #48) and syncing its
specs (new `openspec/specs/ai-flashcard-generation`; `ai-generation-availability` and `observability` modified).
The Generate page now follows a streamed answer ("Writing flashcard N of M", cards as they arrive), Cancel stops
the AI call and keeps what arrived, a failure part way keeps its cards with a warning, proposals are selected with
checkboxes, one dialog asks before unsaved work is lost, the menu's Logout goes through `/logout`, and the page is
Bootstrap only.

Updated:
- `features/ai-flashcard-generation.md`: rules rewritten for progress, Cancel, break-off, checkboxes, saving and the
  confirmation (28 rules); user flow, implementation, test coverage; new sources.
- `architecture/generation-job-flow.md`: own cancellation per job, proposals added as they arrive, final states,
  `AnswerCutShort`, failures keeping proposals, `CancelAsync` returning the state, `Dispose`, polling every 500 ms.
- `architecture/openrouter-integration.md`: new section on the streamed completion (events, errors inside the
  stream, idle timeout, closing on cancel), token limit per card, configuration rows `StreamIdleTimeout` and
  `FakeModelCardDelay`, `EnableStreaming` removed, the measured token use.
- `business-rules/ai-generation-availability.md`: the fake model returns cards one at a time; the error applies
  before the first card.
- `architecture/application-logging.md`: generation and OpenRouter events (4029 `OpenRouterStreamErrorReported`,
  4030 `StreamedAnswerUnreadable`, proposal counts on cancel and failures, nothing per card above Debug).
- Logout through `/logout`: `features/site-navigation.md`, `features/user-login-and-logout.md`,
  `architecture/authentication-session.md`.
- `glossary.md` (Accept All, live progress, streamed answer, break-off, unsaved-work confirmation, generation job,
  fake model, logout), `features/information-pages.md` (About Technicalities claims re-checked, all still true),
  `architecture/application-layers.md` (Generate no longer uses MudBlazor), `features/manual-flashcard-creation.md`.
- `index.md`: three entries re-described.

Reviewed with only the frontmatter refreshed: `architecture/ci-cd-and-startup.md`, `architecture/database.md`,
`architecture/local-observability.md`, `architecture/mcp-server.md`, `business-rules/flashcard-content-limits.md`,
`business-rules/flashcard-ownership.md`, `data-model/flashcard-entity.md`, `data-model/user-entity.md`,
`features/account-settings.md`, `features/connected-apps.md`, `features/flashcard-deletion.md`,
`features/flashcard-list-and-filters.md`, `features/leaderboard.md`, `features/mcp-flashcards-tool.md`,
`features/oauth-authorization.md`.

Lint before: 8 errors (code references to `GenerateAsync`, `HandleBulkReject`, `HasUnsavedEdits`, `OnToggleReject`
and the deleted `LoadingOverlay.razor`) and 26 stale pages. Lint after: 0 errors; 17 warnings, all
`discrepancy-open`, as before.

Discrepancies: none new. On `features/ai-flashcard-generation.md` the "Logging" discrepancy was out of date (the
source text has not been logged since change `add-log-export`) and was removed; "Per-proposal actions" narrowed
(each proposal can now be selected on its own). On `architecture/openrouter-integration.md` the historical plan's
streaming is now implemented; retries, rate limiting, a model registry and cost calculation are still missing.

Confidence medium: `features/ai-flashcard-generation.md`, `architecture/openrouter-integration.md`,
`business-rules/ai-generation-availability.md` and `architecture/application-logging.md` cite the synced
`openspec/specs/` files and the archived change folder, which were not committed yet when this ingest ran.

Follow-up: the archive commit `1fa1259` committed those files unchanged. The four pages, with
`architecture/database.md` and `architecture/local-observability.md` (which cite the observability spec), were
verified against it and set to `verified_commit` `1fa1259` and `confidence: high`.
