# Fiszki Wiki Index

Catalog of every page in this wiki. Read this first, then open the pages that match the
question. Maintained by the agent; every ingest updates it. See [SCHEMA.md](SCHEMA.md).

Format of an entry: `- [[page-name]] - one-line description`.

## Features

How user-visible features work: business rules and implementation.

- [[ai-flashcard-generation]] - how a user generates flashcard proposals with AI and follows them as they stream in ("Writing flashcard N of M"), cancels keeping what arrived, selects proposals with checkboxes or Accept All, edits and saves them, and is asked before unsaved work is lost: input limits, what is saved, the notice when AI generation is not available, and the error or break-off warning (no placeholder cards) when a generation fails
- [[manual-flashcard-creation]] - how a user creates a flashcard by hand in the dialog: required fields, tags, limits, what is shown, and the service-only update with no screen
- [[user-registration]] - how a visitor creates an account: the form disabled until the page is ready so typed text is not lost, fields, the mismatch message that does not block registration, email and password rules, duplicates, automatic login
- [[user-login-and-logout]] - how a user signs in and out: messages, the temporary block after too many failed attempts, inactive accounts, protected pages and the redirect to the Login page, menu, how long the login lasts, that it is separate from the OAuth sign-in, what is missing
- [[flashcard-list-and-filters]] - what the Flashcards page shows: states, newest-first list of active cards capped at 100, counters that include archived cards and filter, the learning progress bar, card and list views, flipping, and what is missing
- [[flashcard-archiving]] - how a user marks a flashcard as learned ("I learned it"), the archived view with restore and delete, the learning progress percentage and archived count, and what counts toward 100%
- [[site-navigation]] - the side menu for logged-out and logged-in users and its order and separators (Connected apps and Account included), open and protected pages, the menu-less OAuth sign-in and consent pages, layout, error handling, and how it is tested
- [[information-pages]] - what Home, How to Start, Examples, About Technicalities and About Me contain, the About Technicalities spec rules, and a table of their claims checked against the code, the workflow and the repository
- [[flashcard-deletion]] - how a user permanently deletes their own flashcard, active or archived: confirmation dialog, ownership check, cascade to learning progress, effect on counters, progress and points
- [[leaderboard]] - how active users are ranked by points (1 per flashcard plus 3 per archived flashcard): the flashcards, archived, learning progress and points columns, ordering and tie-break by the latest creation or archiving, masked emails, 30 per page, the motivation banner, and what the tests cover
- [[mcp-leaderboard-tool]] - the leaderboard in AI assistants (MCP tool get_leaderboard): same ranking and masking, optional page, the caller's place and gap, text form and the leaderboard view
- [[mcp-flashcards-tool]] - flashcards in AI assistants (MCP tool get_user_flashcards): "show my flashcards" without an email, administrators reading anyone's by email, foreign emails look unknown, 1000 cap, text form and the flip-card view
- [[oauth-authorization]] - how an outside app (an MCP host such as an AI assistant) connects to a user's account: server metadata, client metadata documents fetched safely, pre-registered clients, redirect rules, PKCE, the separate sign-in page, consent with the loopback warning and remembered consent, read-only scopes, token audience, content, lifetimes and refresh rotation, revocation, the authorization rate limit, HTTPS only and 503 when the keys fail
- [[connected-apps]] - the Connected apps page: the apps a user allowed (name, publisher, access, date), only the user's own, Disconnect with confirmation that revokes the consent and refresh tokens, access tokens that run out on their own, and disconnecting all of them with a password change
- [[account-settings]] - the Account page: read-only email, the user's own OpenRouter key (checked before saving, stored encrypted, shown shortened, replace and remove) and the password change with the shared failed-attempt limit and the option to disconnect all connected apps

## Business rules

Cross-cutting rules that apply to more than one feature.

- [[flashcard-ownership]] - users read, update, delete, archive and restore only their own flashcards; foreign ids behave as not found; the one exception is an administrator reading (never changing) any user's flashcards through MCP
- [[flashcard-content-limits]] - length and tag limits for manual create, AI save and update, what screens enforce, and where the limits disagree
- [[credential-rules]] - email and password rules at registration, login, the OAuth sign-in and the password change side by side, the failed-attempt limit, the gaps between them and the weak policy
- [[login-throttling]] - the failed sign-in limit per email shared by the Login page, the OAuth sign-in page and the password change: what counts, the block even with the right password, the blocking message, unknown emails alike, reset on success, and the in-memory, per-instance trade-offs
- [[ai-generation-availability]] - which OpenRouter key a user's AI generation uses (own key, then the application's, never a silent fallback), the key states (not configured, rejected, no credits, available, unknown) and how they are checked and remembered, the texts on Generate and Flashcards, the website working without any key, and the fake model of test mode

## Architecture

Layers, components, services, integration points.

- [[application-layers]] - Blazor Server layers, direct UI-to-service calls with no HTTP API for the pages, the OAuth endpoints (plus /metrics in development and test), the outbound calls, the MCP server as a second host, user identity flow, database provider and test mode, and the layer rules the architecture tests (ArchUnitNET) enforce
- [[openrouter-integration]] - the minimal OpenRouter chat client: the key sent per request, the streamed completion (server-sent events, errors inside the stream, idle timeout, closing the answer on cancel), the token limit per card, the key check, configuration (application key, encryption key, fake model, stream idle timeout), error mapping (401, 402, 403), no retries or rate limiting
- [[generation-job-flow]] - in-memory generation jobs with their own cancellation, the availability check and key resolution before they start, proposals added as they stream in, polling every 500 ms, final states and failure kinds that keep what arrived, and what cancel, the end of the circuit and saving really do
- [[authentication-session]] - the in-memory login state per browser connection, which pages change it through IUserSession, the cookie setup whose login path redirects direct visits to protected pages, the separate OAuth sign-in cookie, page protection, roles the website never checks
- [[ci-cd-and-startup]] - what the CI/CD workflow and application startup really do: browser tests on pull requests only (against a test-mode website that runs in the Development environment), local telemetry at startup, the database check after the start, the status check that decides by event, the unit, MCP, architecture and database tests, the website deploy after a push to main (and the fix that made it run again), the conditional MCP server deploy, manual runs, and what is missing: migrations, post-deploy health check, rollback, staging
- [[mcp-server]] - the MCP server for AI assistants: OAuth protected resource, caller and scope checks, read-only tools, schema-checked structured content, a view for every tool, local-only metrics and traces, configuration and deployment
- [[local-observability]] - metrics and traces with OpenTelemetry for local development and test runs only: /metrics, the OTLP endpoint switch and the http-telemetry profile, what metrics and spans contain and leave out, and the local Prometheus, Tempo, Loki and Grafana stack with the Fiszki dashboard, the Logs view and the links between traces and logs
- [[application-logging]] - how both applications log what they do: source-generated log events with stable names and ids per area, what a log may contain (no credentials or user content; users only by account id and masked email), library levels, where logs go (console, Loki locally, Grafana Cloud for the deployed applications when configured) and the event catalog by area
- [[database]] - where the data lives (Azure SQL Database when deployed, SQL Server in a container locally and in the database tests, in-memory in test mode), connections with retries, the model conventions SQL Server needs (UTC dates, case-insensitive email collation, tags as JSON, one cascade path), the single migration and its idempotent script applied by hand, the database check after the start, and the Testcontainers database tests

## Data model

Entities, relations, constraints, migrations.

- [[flashcard-entity]] - flashcards table: fields including the nullable archived-at time, creation source, ownership and delete cascade
- [[user-entity]] - users table: unique case-insensitive email, role (checked only by the MCP flashcards tool), active flag, counters, the encrypted own OpenRouter key and its last four characters, cascade, how OAuth authorizations and tokens refer to a user, and which fields are ever used or changed
- [[learning-progress-entity]] - learning_progress table: spaced-repetition state, one-to-one with a flashcard, cascade delete; not the learning progress percentage

## Syntheses

Saved answers, comparisons and analyses with lasting value.

_No pages yet._

## Reference

- [[glossary]] - domain terms and synonyms used across the wiki
