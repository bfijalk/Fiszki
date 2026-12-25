---
title: Glossary
type: glossary
summary: Domain terms of the Fiszki project with English synonyms, so that lexical search finds the right page whichever word is used.
tags: [glossary, terminology, synonyms, database, sql-server, database-tests, leaderboard, points, masked-email, archive, learned, learning-progress, mcp, ai-assistant, administrator, architecture-tests, archunit, user-session, oauth, consent, connected-apps, login-throttling, ci-cd, functional-tests, registration, observability, telemetry, metrics, traces, monitoring, prometheus, grafana, tempo, account, own-key, api-key, key-state, fake-model, password-change, ai-availability, logging]
sources:
  - Fiszki.Database/Entities/Flashcard.cs
  - Fiszki.Database/Entities/LearningProgress.cs
  - Components/Pages/Flashcards.razor
  - Fiszki.Services/Services/GenerationService.cs
  - Components/Pages/Generate/ProposalsSection.razor
  - Components/Pages/Generate/SourceInputForm.razor
  - Fiszki.Services/Services/FlashcardService.cs
  - Fiszki.Services/Validation/CreateFlashcardCommandValidator.cs
  - Fiszki.Services/Services/UserService.cs
  - Authentication/CustomAuthStateProvider.cs
  - Authentication/IUserSession.cs
  - Fiszki.ArchitectureTests/LayerTests.cs
  - Fiszki.Database/Entities/User.cs
  - Components/Layout/NavMenu.razor
  - Program.cs
  - Components/Pages/Leaderboard.razor
  - Fiszki.Services/Services/LeaderboardService.cs
  - Fiszki.Services/Services/EmailMasker.cs
  - Fiszki.Services/Services/UserFlashcardsService.cs
  - Fiszki.McpServer/Tools/FiszkiTools.cs
  - Fiszki.McpServer/Tools/FiszkiResources.cs
  - Fiszki.McpServer/Authentication/ScopeCheckMiddleware.cs
  - .github/workflows/ci-cd.yml
  - Components/Pages/Register.razor
  - Components/Pages/ConnectedApps.razor
  - Components/Pages/OAuth/SignIn.razor
  - Components/Pages/OAuth/Consent.razor
  - OAuth/Setup/OAuthServerSetup.cs
  - Fiszki.Services/Services/LoginAttemptLimiter.cs
  - Observability/TelemetrySetup.cs
  - monitoring/compose.yaml
  - test-mode.sh
  - Components/Pages/Account.razor
  - Fiszki.Services/Services/AiGeneration/AiGenerationAvailability.cs
  - Fiszki.Services/Services/AiGeneration/FakeAiGenerationAvailability.cs
  - Fiszki.Services/Hosting/DatabaseStartupCheck.cs
  - database/compose.yaml
  - Fiszki.DatabaseTests/SqlServerFixture.cs
  - Fiszki.Database/Configurations/LearningProgressConfiguration.cs
  - Components/Pages/Generate/ProposalCard.razor
  - Components/Pages/Generate/GenerationProgress.razor
  - Components/Pages/GeneratePage.razor.cs
  - Fiszki.Services/Services/OpenRouter/OpenRouterChatService.cs
verified_commit: 4ff449cb51120d79e1fba0f028fe9959aa465f9d
confidence: high
---

# Glossary

Each entry lists English synonyms so lexical search finds the right page whichever word is
used. The wiki is written in English only; questions asked in another language are
translated by the agent before searching.

| Term | Synonyms | Meaning | Pages |
|---|---|---|---|
| Flashcard | card | One question and answer pair owned by a user; table `flashcards` | [[flashcard-entity]], [[flashcard-deletion]] |
| Front / Question | front side, prompt | `FrontContent`; shown as "Question" in the UI | [[flashcard-entity]] |
| Back / Answer | back side, explanation | `BackContent`; shown as "Answer" in the UI | [[flashcard-entity]] |
| Creation source | source, AI generated, manual | `Ai` or `Manual`; drives the "AI Generated" and "Manual" counters | [[flashcard-entity]] |
| Owner | user, account | The user whose id is stored on a flashcard; only the owner can read, change or delete it | [[flashcard-ownership]] |
| Learning progress (table) | spaced repetition, review schedule | Per-flashcard review state (ease factor, interval, next review date) in the `learning_progress` table; nothing writes it, and it is **not** the learning progress percentage | [[learning-progress-entity]] |
| Learning progress (percentage) | progress, progress bar, learned share, percent learned | The share of a user's flashcards that are archived, in whole percent rounded down; shown on the Flashcards page and in the leaderboard, never used for ranking | [[flashcard-archiving]], [[leaderboard]] |
| Archive / archived | learned, "I learned it", mark as learned, archived view | Marking a flashcard as learned after a confirmation; it leaves the active list, goes to the Archived view, can be restored or deleted, and gives 3 extra points; stored as `ArchivedAt` | [[flashcard-archiving]], [[flashcard-entity]] |
| Restore | unarchive, undo archive | Returning an archived flashcard to the active list without a confirmation; it loses the 3 extra points | [[flashcard-archiving]] |
| Delete confirmation dialog | confirm deletion, modal | The "Confirm Deletion" dialog shown before a flashcard is deleted | [[flashcard-deletion]] |
| Permanent deletion | hard delete, remove | The flashcard row is removed; there is no soft delete, trash or undo | [[flashcard-deletion]] |
| Idempotent deletion | silent no-op, repeated delete | Deleting an unknown or foreign flashcard id does nothing and raises no error | [[flashcard-deletion]], [[flashcard-ownership]] |
| Cascade delete | cascading, ClientCascade | Deleting a parent row removes dependent rows: user to flashcards, flashcard to learning progress; a user's learning progress goes in the database through their flashcards, because SQL Server refuses a second cascade path | [[flashcard-entity]], [[learning-progress-entity]], [[database]] |
| Test mode | in-memory database | Run with an in-memory database instead of SQL Server (`Test` environment, `TestMode` setting or `--test-mode`); `test-mode.sh` and the CI job start the website in the Development environment with test mode on, only the in-process tests use the `Test` environment; only in test mode can the fake AI model be used | [[application-layers]], [[ci-cd-and-startup]], [[ai-generation-availability]] |
| Proposal | suggestion, generated card, candidate | A flashcard suggested by the AI that is not saved until the user selects and saves it; it has a front, a back, an example and notes; it appears on the page as soon as the AI has written it | [[ai-flashcard-generation]], [[generation-job-flow]] |
| Source text | input text, topic text | The text, 50 to 5000 characters, typed on the Generate page; the prompt uses it as a topic | [[ai-flashcard-generation]] |
| Maximum cards | max cards, card limit | Upper limit of proposals to request, 1 to 50, default 20 | [[ai-flashcard-generation]] |
| Accept All | select all, bulk accept | Selects every proposal for saving. Since 2026-12-24 each proposal also has its own checkbox, and Reject, Undo and Reject All are gone: a proposal that is not selected is not saved | [[ai-flashcard-generation]] |
| Live progress | progress, streaming, "Writing flashcard N of M", progress panel | The panel on the Generate page while a generation runs: the stage, "Writing flashcard N of M", a progress bar, the elapsed time and Cancel; it replaced a full-screen overlay on 2026-12-24 | [[ai-flashcard-generation]], [[generation-job-flow]] |
| Streamed answer | streaming, server-sent events, SSE, stream | OpenRouter's answer read part by part, so each flashcard can be taken as soon as it is complete; an idle timeout ends an answer that stalls | [[openrouter-integration]], [[generation-job-flow]] |
| Break-off | broken off generation, cut short, partial generation, "AI stopped after" | A generation that fails after some flashcards arrived; they stay on the page with a warning and Try Again | [[ai-flashcard-generation]], [[generation-job-flow]] |
| Unsaved-work confirmation | leave warning, leave dialog, unsaved changes, "Leave page", "Discard", navigation lock | The single dialog the Generate page shows before a running generation or selected proposals would be lost (leaving, Logout, generating again, Try Again); the browser asks on a reload | [[ai-flashcard-generation]] |
| Generation job | job, generation run | In-memory record of one generation with a state, its own cancellation and the proposals that arrived; completed, failed and canceled are final | [[generation-job-flow]] |
| Placeholder proposals | fallback, mock generation, dummy cards | **Removed on 2026-12-22.** Fake cards ("Polish Word 1") that used to replace a failed AI call and look like a successful generation; a failed generation now shows an error with Try Again | [[ai-flashcard-generation]], [[openrouter-integration]] |
| Own OpenRouter key | personal key, user key, own API key, bring your own key, BYOK | The OpenRouter API key a user saves on the Account page; stored encrypted and used instead of the application's key | [[account-settings]], [[ai-generation-availability]] |
| Application key | app key, shared key, `OpenRouter:ApiKey` | The OpenRouter key in the application's configuration, used for every user without their own key; optional | [[ai-generation-availability]], [[openrouter-integration]] |
| Key state | AI availability, key status, key check | Whether the key used for a user works: not configured, rejected (wrong, revoked or expired), no credits, available, or unknown (treated as available); checked with OpenRouter's key endpoint and remembered for a while | [[ai-generation-availability]] |
| AI generation not available | AI unavailable notice, no API key, missing key | The notice on the Generate page (with the reason and "Create flashcard manually") and the disabled generate buttons on the Flashcards page when the key state does not allow generation | [[ai-generation-availability]], [[ai-flashcard-generation]], [[flashcard-list-and-filters]] |
| Fake AI model | fake model, mock AI, `UseFakeModel`, test model | In test mode only, a stand-in for OpenRouter that returns "Test card N" proposals one at a time (`FakeModelCardDelay`) and rejects keys containing "rejected"; used by local browser tests, never by CI | [[ai-generation-availability]], [[ci-cd-and-startup]] |
| Account page | account settings, profile, user settings, `/account` | The logged-in page with the read-only email, the own OpenRouter key and the password change | [[account-settings]] |
| Encryption key for user keys | `OpenRouter:UserKeyEncryptionKey`, user key encryption key, temporary key | The 32-byte key from configuration that encrypts saved own keys (AES-256-GCM); without it saving is unavailable, except in Development and test mode, where a temporary key is used | [[account-settings]] |
| Password change | change password, new password, current password | Changing the password on the Account page; the current password counts toward the sign-in limit and the change can disconnect all connected apps | [[account-settings]], [[credential-rules]], [[login-throttling]] |
| OpenRouter | LLM gateway, AI provider | The external service used to call language models | [[openrouter-integration]] |
| Structured output | JSON schema response | An AI answer constrained to a JSON schema and parsed into objects | [[openrouter-integration]] |
| Manual flashcard | hand-made card, created by the user | A flashcard typed in the Create Manual Flashcard dialog; creation source `Manual` | [[manual-flashcard-creation]] |
| Create dialog | create modal, Add Manual Card, Create Manually | The "Create Manual Flashcard" dialog opened from the Flashcards page | [[manual-flashcard-creation]] |
| Tags | labels, keywords | Optional free-form labels stored with a flashcard, at most 10 of up to 50 characters; not shown anywhere in the UI | [[manual-flashcard-creation]], [[flashcard-content-limits]] |
| Content limits | length limits, maximum length | The maximum text and tag sizes enforced by the validators, which differ between manual create, AI save and update | [[flashcard-content-limits]] |
| Concurrency check | stale update, expected update time | The service refuses an update when the caller's last seen update time no longer matches the stored one | [[manual-flashcard-creation]] |
| Registration | sign-up, create account, register | Creating an account on the Register page, whose form is disabled until the page is ready; the user is logged in automatically afterwards | [[user-registration]] |
| Page ready | interactive, prerendering, prerendered page, connected, RendererInfo.IsInteractive, disabled form | The moment a page that the server first sent as finished HTML has connected to the server and starts reacting to input; the Register form stays disabled until then so nothing typed is lost | [[user-registration]] |
| Login | sign-in, authentication, website login | Signing in with email and password on the Login page; it lasts only for the current browser connection and is separate from the OAuth sign-in that connects an outside app; failed attempts count toward the sign-in block | [[user-login-and-logout]], [[authentication-session]], [[login-throttling]] |
| Protected page | login-required page, Authorize, not authorized, login redirect | A page with `Authorize` (Flashcards, Generate, Leaderboard, Connected apps); a direct visit without a login is redirected to `/login` | [[authentication-session]], [[user-login-and-logout]] |
| Sign-in block | too many attempts, throttling, login throttling, blocked email, lockout, failed sign-in limit, brute force | A temporary refusal of every sign-in for an email after too many failures (`LoginAttemptLimiter` `MaxFailures`/`Window`/`BlockDuration`), shared by the Login page and the OAuth sign-in; not an account lock | [[login-throttling]], [[user-login-and-logout]] |
| Logout | sign-out | Clearing the login on the logout page, which the menu button opens; the Generate page may ask first | [[user-login-and-logout]] |
| Circuit | connection, session | The server-side connection of one browser tab to the Blazor application; the login lives as long as it | [[authentication-session]] |
| Authentication state | logged-in state, claims, user session, IUserSession | The in-memory record of who is logged in, with user id, email and role claims; pages set and clear it through the user session (`IUserSession`) | [[authentication-session]] |
| Credentials | email and password, login data | The email and password rules, which differ between registration and login | [[credential-rules]] |
| Role | user role, Basic, Admin | Account role stored on the user and put in the login claims; the website never checks it, only the MCP flashcards tool does (an `Admin` may read any user's flashcards there) | [[user-entity]], [[authentication-session]], [[mcp-flashcards-tool]] |
| Administrator | admin, Admin role | A user with the role `Admin`; set by hand in the database; can read, never change, any user's flashcards through the MCP tool `get_user_flashcards` | [[mcp-flashcards-tool]], [[flashcard-ownership]], [[user-entity]] |
| Active account | inactive account, IsActive | A flag that blocks login when false, also on the OAuth sign-in and when an app refreshes its token; failed sign-ins of an inactive account still count toward the sign-in block; nothing in the application sets it to false | [[user-entity]], [[user-login-and-logout]], [[oauth-authorization]], [[login-throttling]] |
| Password hash | BCrypt, stored password | The only form in which the password is stored: a BCrypt hash with work factor 12 | [[credential-rules]], [[user-entity]] |
| Flashcards page | my flashcards, flashcard list, main screen | The `/flashcards` page: list, counters, views and the entry point for creating, deleting and generating | [[flashcard-list-and-filters]] |
| Counters | statistics, stat cards, Total Cards, AI Generated, Manual | The three cards at the top of the Flashcards page; they count all the user's cards, archived ones included, and are also the filter buttons | [[flashcard-list-and-filters]], [[flashcard-archiving]] |
| Filter | filter by source, AI filter, Manual filter | Showing only AI-generated or only manual cards by clicking a counter; no active test covers it | [[flashcard-list-and-filters]] |
| Card view / List view | grid view, list mode, view mode | The two ways to show flashcards; card view is the default and the only one that can flip cards | [[flashcard-list-and-filters]] |
| Flip | show answer, show question, turn card | Turning a card in card view to see its back; the state is not saved | [[flashcard-list-and-filters]] |
| Empty state | no flashcards yet | The "No flashcards yet" message with the "Generate with AI" (disabled when AI generation is not available) and "Create Manually" buttons; shown only to a user with no flashcards at all (a filter that matches nothing, or everything archived, shows a short message instead) | [[flashcard-list-and-filters]], [[flashcard-deletion]], [[flashcard-archiving]] |
| Navigation menu | menu, navbar, sidebar | The side menu: Home first; for logged-in users the Flashcards, Generate, Leaderboard and Connected apps group sits above the open links, separated by a line, with Logout last; visitors see the open links and Login | [[site-navigation]] |
| Leaderboard | ranking, rank, top users, scoreboard | The `/leaderboard` page that ranks active users by points and tells the user how far the user above is | [[leaderboard]] |
| Points | score, flashcard count, bonus | One point per flashcard a user currently owns, AI and manual alike, plus 3 more for each archived (learned) flashcard, so an archived card is worth 4; deleting or restoring a flashcard takes points back | [[leaderboard]], [[flashcard-archiving]] |
| Rival | competitor, user above, nearest user above | In the leaderboard banner, the user directly above the current user, or users with exactly the same points | [[leaderboard]] |
| Masked email | hidden email, anonymized email | How other users appear in the leaderboard: the first two characters, `***` and the domain | [[leaderboard]] |
| Menu separator | divider, menu line | The thin line between menu groups, shown only to logged-in users | [[site-navigation]] |
| Information pages | home, how to start, examples, about, landing | The five open pages with fixed text; the claims of Home, How to Start and Examples often differ from the code, while About Technicalities was brought in line with it | [[information-pages]] |
| About Me | author page, developer profile | The `/about` page: a profile of the application's developer; unrelated to the "About" link in the top bar, which opens external documentation | [[site-navigation]], [[information-pages]] |
| Sample flashcards | examples, demo cards | The ten cards written into the Examples page; not real user data | [[information-pages]] |
| Pipeline | CI, CI/CD, workflow, GitHub Actions | The workflow that builds, tests and deploys; it runs the browser tests only for pull requests and never applies database migrations | [[ci-cd-and-startup]] |
| Functional tests | E2E tests, browser tests, Playwright tests, SpecFlow scenarios | Browser tests run against the website in test mode; in CI they run only for pull requests into main, never again after the merge | [[ci-cd-and-startup]] |
| Main-merge rule | repository ruleset, branch protection, up to date before merging | The GitHub setting that lets changes reach main only through up-to-date pull requests whose browser tests and status check passed; it is not stored in the repository | [[ci-cd-and-startup]] |
| Manual run | workflow_dispatch, deploy_mcp, manual dispatch | A pipeline run started by hand: it builds and runs the unit tests, skips the browser tests, and deploys only the MCP server, on main with `deploy_mcp` | [[ci-cd-and-startup]] |
| Required status check | merge check, gate | The pipeline job that fails unless build and unit tests passed; on a pull request it also requires the browser tests, on a push (main included) it accepts them as skipped; it does not run on manual runs | [[ci-cd-and-startup]] |
| Architecture tests | architecture rules, layer rules, dependency rules, ArchUnit, ArchUnitNET, namespace cycles | Tests that read the compiled assemblies and fail when code breaks a layer, dependency or naming rule; they run in the unit-test job | [[application-layers]], [[ci-cd-and-startup]] |
| Deployment | deploy, release, Azure, App Service | Publishing the website to its production web app on Azure App Service after a push to main whose status check passed, without rerunning the browser tests; the MCP server goes to its own web app when its inputs changed, or on a manual run on main with `deploy_mcp` | [[ci-cd-and-startup]] |
| Startup | boot, initialization | What the application does when it starts: pipeline setup and a database check, plus test-data seeding in test mode | [[ci-cd-and-startup]] |
| MCP | Model Context Protocol, AI assistant integration, connector | The standard protocol through which AI assistants call tools; Fiszki offers it from a separate app, the MCP server | [[mcp-server]] |
| MCP host | AI assistant, AI client, Claude, VS Code, Claude Code | The AI application that connects to the MCP server on the user's behalf after the user signs in to Fiszki and agrees on the consent page | [[mcp-server]], [[oauth-authorization]] |
| MCP server | Fiszki.McpServer | The second Fiszki application, at `/mcp`, that offers the read-only tools; deployed as its own web app on Azure App Service | [[mcp-server]] |
| MCP tool | tool, get_leaderboard, get_user_flashcards | A read-only operation an AI assistant can call: `get_leaderboard` (the ranking and the caller's place) and `get_user_flashcards` (own flashcards, or anyone's for an administrator) | [[mcp-leaderboard-tool]], [[mcp-flashcards-tool]] |
| MCP App view | view, MCP Apps, UI resource, flip cards, card view | The HTML page linked to a tool, which hosts with MCP Apps show in the chat instead of text; every tool has one (`ui://fiszki/leaderboard.html`, `ui://fiszki/flashcards.html`) | [[mcp-server]], [[mcp-leaderboard-tool]], [[mcp-flashcards-tool]] |
| Text form | text summary, fallback text | The readable text every tool result carries, which hosts without MCP Apps show | [[mcp-leaderboard-tool]], [[mcp-flashcards-tool]] |
| Scope | permission, access right, leaderboard:read, flashcards:read, offline_access | What an access token allows; the user grants scopes on the consent page, each MCP tool needs its own scope, and a missing one answers HTTP 403 `insufficient_scope` | [[mcp-server]], [[oauth-authorization]] |
| Access token | token, bearer token, JWT | The short-lived token the Fiszki website issues to an MCP host (`OAuthServerSetup` `AccessTokenLifetime`); it names the user (`sub`), the scopes and the MCP server as audience | [[mcp-server]], [[oauth-authorization]] |
| OAuth authorization server | OAuth, OAuth 2.1, OpenIddict, authorization server, connect an app | The part of the website that lets outside apps, such as MCP hosts, get access tokens for a user after the user signs in and agrees | [[oauth-authorization]] |
| Client metadata document | CIMD, client id metadata document, client_id URL | The JSON document at an HTTPS address that an app uses as its client id; Fiszki fetches it safely and takes the app's name and redirect addresses from it | [[oauth-authorization]] |
| Pre-registered client | test client, plain client id | A client with a plain id listed in the configuration instead of a metadata document; only the Development and Test configurations list one | [[oauth-authorization]] |
| PKCE | code challenge, code verifier, S256 | Proof that the app exchanging an authorization code is the one that asked for it; required, with the S256 method only | [[oauth-authorization]] |
| OAuth sign-in | app sign-in, authorization sign-in, /oauth/signin | The menu-less page where a user enters their Fiszki email and password to connect an outside app; same checks and failed-attempt count as the Login page, and its short-lived cookie (`OAuthSignIn` `Lifetime`) does not log into the website | [[oauth-authorization]], [[authentication-session]], [[credential-rules]], [[login-throttling]] |
| Consent | allow, deny, grant, consent page | The user's Allow on the consent page, stored as an authorization for one app and its scopes; reused for the same or fewer scopes, revoked by Disconnect | [[oauth-authorization]], [[connected-apps]] |
| Refresh token | offline access, offline_access, stay connected | Lets an app get new access tokens without the user; issued only with `offline_access`, replaced on every use, refused after a disconnect or for an inactive account | [[oauth-authorization]] |
| Connected apps | authorized apps, app access, connected applications | The `/connected-apps` page that lists the apps a user allowed and lets the user disconnect them | [[connected-apps]] |
| Disconnect | revoke, remove app, revoke access | Revoking an app's consent and refresh tokens from the Connected apps page; an access token already issued works until it expires | [[connected-apps]] |
| Local observability | telemetry, monitoring, OpenTelemetry, OTel, observability stack | Metrics and traces the website and the MCP server produce only in the Development and Test environments, for watching local runs and browser tests; the deployed applications produce none (they send only logs) | [[local-observability]] |
| Log event | log entry, structured log, LoggerMessage, event name, event id | One kind of thing the applications log, a source-generated `[LoggerMessage]` method with a stable name (such as `SignInRefused`) and an id in its area's range; searched in Loki with `event_name` | [[application-logging]] |
| Logs endpoint | OTEL_EXPORTER_OTLP_LOGS_ENDPOINT, log export, Loki, Grafana Cloud | Where an application sends its logs over OTLP; setting it, in any environment, is what turns the export on: Loki locally, Grafana Cloud for the deployed applications | [[application-logging]], [[local-observability]] |
| Masked email (logs) | not an email, log masking | In logs a user appears by account id and by the address masked as on the leaderboard; a value that is not an address becomes `(not an email)` | [[application-logging]] |
| Metrics | /metrics, Prometheus metrics, counters, request rate, scrape | Numbers over time (requests per route, circuits, UI events, outgoing calls, runtime) served at `/metrics` and collected by Prometheus every 5 seconds; labelled by route template, never with user data | [[local-observability]] |
| Trace | span, tracing, distributed trace, Tempo | The record of one request, Blazor event or MCP call with a span for each step (SQL command, outgoing call); sent over OTLP to Tempo; never holds passwords, tokens or query values | [[local-observability]], [[mcp-server]] |
| Monitoring stack | Prometheus, Tempo, Loki, Grafana, monitoring/, compose, docker, podman | The local containers in `monitoring/` that collect metrics, traces and logs and show them; started with one compose command, reachable on 127.0.0.1 only | [[local-observability]] |
| OTLP endpoint | OTEL_EXPORTER_OTLP_ENDPOINT, http-telemetry, telemetry launch profile | Where an application sends its traces; setting it (the `http-telemetry` launch profile, `test-mode.sh`) is also what turns tracing on, so CI and the default `http` profile send none | [[local-observability]] |
| Fiszki dashboard | Grafana dashboard, home dashboard | The provisioned Grafana dashboard of the local stack: traffic by route, circuits, SignalR, UI events, outgoing calls, MCP operations, runtime and recent traces | [[local-observability]] |
| Database | SQL Server, Azure SQL, Azure SQL Database, connection string, `FiszkiDatabase` | Where both applications keep their data: Azure SQL Database when deployed, SQL Server in a container locally (`database/compose.yaml`) and in the database tests, the in-memory provider in test mode; PostgreSQL until 2026-12-23 | [[database]], [[application-layers]] |
| Schema script | idempotent script, migration script, `docs/migrations`, InitialCreate | The idempotent SQL script of every migration, applied by hand because neither the applications nor the pipeline apply migrations; needs `QUOTED_IDENTIFIER` on (`sqlcmd -I`) | [[database]], [[ci-cd-and-startup]] |
| Database start check | DatabaseReachable, DatabaseUnreachable, startup check | The background check after an application starts: retries for up to two minutes, logs the database as reachable or once as unreachable, and never delays the start | [[database]], [[application-logging]] |
| Database tests | Fiszki.DatabaseTests, Testcontainers, SQL Server tests, integration tests against the database | Tests that start SQL Server in a container and run the migration and the queries the in-memory provider cannot show; a step of the Unit Tests job | [[database]], [[ci-cd-and-startup]] |
