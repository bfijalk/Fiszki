# Design

## Context

See proposal.md for why. The current state that shapes the approach:

- **Why the page dies.** `OpenRouterChatService`'s constructor throws when `OpenRouter:ApiKey` is empty
  (`ValidateOptions`). `GenerationService` takes the client through DI and `GeneratePage` injects
  `IGenerationService`, so the page cannot be created. Every page is interactive (Blazor Server), so the
  exception ends the user's circuit, not only the page.
- **Key handling today.** The key is read once from `OpenRouterOptions` and put in the typed `HttpClient`'s
  `DefaultRequestHeaders` in the constructor. HTTP errors become typed exceptions in
  `HandleErrorResponseAsync`: 401 and 403 both become `OpenRouterAuthException`, 402 falls into the generic
  `OpenRouterFatalException`. `GenerationService.GenerateFlashcardsWithOpenRouter` catches every exception and
  returns `GenerateMockProposals`, so a job only fails for problems outside the AI call; and when it does,
  `GeneratePage.PollGenerationStatus` ignores the job's `Error` and shows only "Generation failed".
- **OpenRouter facts used here** (from OpenRouter's API reference, checked 2026-12-22): `GET /api/v1/key` returns
  the calling key's details, among them `limit_remaining` (number or null) and `expires_at`, and answers 401 for
  a missing, invalid, disabled, revoked or expired key. Chat completions answer 401 for the same key problems,
  402 for insufficient credits, 403 for a guardrail, budget or moderation block, 429 when rate limited.
- **Hosts.** The website (`Program.cs`) and the MCP server (`Fiszki.McpServer/Program.cs`) both call
  `AddFiszkiServices(configuration)`. The website computes `isTestMode` (Test environment, `TestMode` setting or
  `--test-mode`). The OAuth server already uses temporary keys when `IsDevelopment() || isTestMode`, and
  otherwise loads configured keys and switches itself off (503 plus a critical log) when they are missing or
  unusable (`OAuthServerSetup.AddKeys`, `UseOAuthAvailability`).
- **Where tests run.** The browser tests run the website with `dotnet run` in the **Development** environment
  with test mode on (`test-mode.sh` locally, `TestMode=true` in CI), so they do not load `appsettings.Test.json`;
  only the in-process integration tests (`WebApplicationFactory`) run in the Test environment (see the archived
  `add-local-observability` design). `test-mode.sh` already forwards `OPENROUTER_API_KEY` as the key. CI passes
  the key from its secret and runs the functional tests for pull requests only.
- **Architecture tests** (`Fiszki.ArchitectureTests/LayerTests.cs`): `Fiszki.Services` must not depend on
  ASP.NET Core; Blazor components must not reference the database; hosts use services through interfaces; no
  namespace cycles. `IConnectedAppsService` lives in the website (`OAuth/ConnectedApps`), not in
  `Fiszki.Services`.
- **Users and sessions.** No code updates a `User` today. The website login is an in-memory identity per circuit
  (`CustomAuthStateProvider`), with no cookie; a reload logs the user out. `UserService.LoginAsync` uses
  `ILoginAttemptLimiter` (`IsBlocked`, `RecordFailure`, `Reset`) per email. Registration's password rules are
  in `RegisterUserCommandValidator` (3 to 128 characters, a digit); the Register page trims the password, login
  does not.
- **Database.** PostgreSQL through EF Core. Migrations are not applied at startup or by the pipeline: each has
  an idempotent SQL script in `docs/migrations/`, run by hand. Test mode uses the in-memory provider with
  `EnsureCreated` and `TestDataSeeder`.
- **Functional tests** already have "Given I have a new Fiszki account" and "the test client is connected to my
  account" steps (`ConnectedApps.feature`), so account scenarios can use a fresh account per scenario.

## Goals / Non-Goals

**Goals:**
- No combination of keys or OpenRouter answers can end a user's circuit or create fake flashcards.
- One place decides which key a user's generation uses and what state it is in; the pages and the generation
  service ask it instead of reading configuration.
- Browser tests run without a key and without network locally, and still against the real model in CI.
- The user's key and passwords never leave the process in clear text except in the request to OpenRouter.

**Non-Goals:**
- Retries, circuit breakers or rate limiting of OpenRouter calls.
- Sharing key states between website instances (each instance keeps its own memory cache).
- Key rotation tooling for the encryption key (the stored format leaves room for it, see D7).
- Logging other sessions out after a password change.
- Fixing the trimming of passwords on the Register page.

## Decisions

### D1. The API key travels with each request

`ChatSession` gets the API key (`CreateSession(model, apiKey)`), and `OpenRouterChatService` sets the
`Authorization` header on each `HttpRequestMessage` instead of `DefaultRequestHeaders`. The constructor no longer
validates the key (it keeps validating the timeout). A key-check method (`CheckKeyAsync(apiKey)`) calls
`GET key` with a short timeout of its own (5 seconds) and returns the raw outcome: accepted (with
`limit_remaining` and `expires_at`), unauthorized, payment required, or unknown.

*Alternatives:* one `HttpClient` per key (more instances, no benefit); keep the constructor check and catch the
DI failure in the page (the service would still be unusable for users with their own key).

### D2. Error mapping distinguishes 401, 402 and 403

`HandleErrorResponseAsync` maps 401 to `OpenRouterAuthException`, 402 to a new
`OpenRouterInsufficientCreditsException` and 403 to a new `OpenRouterForbiddenException` (it is no longer an
auth exception). 429 and 5xx stay as they are. This is what lets D5 mark a key rejected only for a real key
problem: a moderation block (403) of one user's text must not switch AI off for everyone sharing the key.

### D3. One service resolves the key and its state

A new `IAiGenerationAvailability` in `Fiszki.Services`:

```
GetAsync(userId) -> AiAvailability(State, KeySource)      State: NotConfigured | Rejected | NoCredits
                                                                 | Available | Unknown
                                                          KeySource: User | Application | None
ResolveKeyAsync(userId) -> (key, KeySource)               own key (decrypted) -> application key -> none
Report(key, outcome)    <- called by generation           401 -> Rejected, 402 -> NoCredits, 403 -> forget
```

Resolution follows the spec: an own key that cannot be decrypted counts as no own key; a rejected own key is
reported as rejected, never replaced by the application's key. `Unknown` is shown to users as available.

`StartGenerationCommand` gets `UserId`. `GenerationService.StartAsync` resolves the key and its state before
`Task.Run` and throws a new `AiGenerationUnavailableException` (carrying the state) unless the state is
`Available` or `Unknown`; the page answers it by showing the unavailable notice.

### D4. Key states are cached by key, not by user

A singleton cache keyed by the SHA-256 hash of the key (never the key itself, never logged) holds each state:
10 minutes for `Available`, `Rejected` and `NoCredits`, 1 minute for `Unknown`. Keying by key means the
application's key is checked once for all users, and saving, replacing or removing an own key needs no
invalidation: the next page view resolves a different key. `Report` overwrites the entry (401, 402) or removes it
(403, so the next view checks again). The cache uses `TimeProvider`, so tests drive it with the existing
`ManualTimeProvider`.

State from a check: 401 or `expires_at` in the past -> `Rejected`; `limit_remaining` a number <= 0, or 402 ->
`NoCredits`; other 200 -> `Available`; anything else (timeout, network error, 5xx, unreadable body) ->
`Unknown`.

*Alternative:* cache per user id (the application key would be checked once per user, and every key change would
need explicit invalidation).

### D5. Generation failures become job failures with a kind

The prompt and schema code moves out of `GenerationService` into an `IFlashcardProposalGenerator` (D6).
`GenerateMockProposals` is deleted. The background task catches exceptions and sets the job to `Failed` with a
failure kind: `KeyRejected` (auth exception, also reported to D3), `NoCredits` (insufficient credits, reported),
`RateLimited` (429) or `Other` (everything else, including 403 after D3 forgets the state). `GenerationStatusDto`
carries the kind. The page:

- `KeyRejected` / `NoCredits`: re-reads availability and shows the unavailable notice;
- `RateLimited`: `ErrorState` with "Too many requests to the AI service. Please try again in a moment.";
- `Other`: `ErrorState` with "AI generation failed. Please try again.".

`ErrorState` gains the "Create flashcard manually" button next to "Try Again", and `PollGenerationStatus` sets
`ErrorMessage` from the job, fixing the ignored error.

### D6. The fake model is a generator and an availability, chosen by the host

`IFlashcardProposalGenerator` has two implementations: `OpenRouterFlashcardProposalGenerator` (today's prompt,
schema, model and options, now with the key from D3) and `FakeFlashcardProposalGenerator`, which returns
`MaxCards` cards "Test card N" / "Test answer N" / "Test example N". With the fake on, `IAiGenerationAvailability`
never calls OpenRouter: a key containing `rejected` is `Rejected`, anything else (or no key) is `Available`; the
key check on the Account page uses the same rule.

The host decides: `AddFiszkiServices(configuration, hostOptions)` gets a small options record
(`IsTestMode`, `IsDevelopment`). The website passes its values; the MCP server passes defaults (it never
generates). `OpenRouter:UseFakeModel` is honored only when `IsTestMode`; otherwise the website logs a warning at
startup and ignores it.

Where it is switched on: `appsettings.Test.json` (integration tests; they never reach the real OpenRouter
unless a test switches the fake off and stubs the HTTP handler) and `test-mode.sh`, which exports
`OpenRouter__UseFakeModel=true` unless `OPENROUTER_API_KEY` is set, keeping the existing way to run browser tests
against the real model. The CI workflow exports `OpenRouter__UseFakeModel=false` next to the key.

*Alternatives:* a fake `IOpenRouterChatService` (its generic `CompleteStructuredAsync<T>` would need canned JSON
per schema, and the key check would still need its own fake); a fake HTTP handler for browser runs (more
moving parts: two response shapes to keep in sync with OpenRouter). The integration tests do use stubbed HTTP
(`StubHttpMessageHandler`) to cover the real client paths.

### D7. User keys are encrypted with AES-256-GCM and a configured key

A small `IUserSecretProtector` in `Fiszki.Services` uses `System.Security.Cryptography.AesGcm`: a random 96-bit
nonce per encryption, a 128-bit tag, and the user id as associated data, so a value copied to another user's row
fails to decrypt. Stored value: base64 of `version byte (1) | nonce | ciphertext | tag`; the version byte leaves
room for a second key during a future rotation.

The key comes from `OpenRouter:UserKeyEncryptionKey`: 32 bytes in base64, validated like `OAuth:EncryptionKey`.
At startup: configured and valid -> used; configured but invalid -> protection unavailable and a critical log,
in every environment; not configured -> a random key for the life of the process in Development or test mode
(as the OAuth server does), otherwise unavailable with a critical log. Unavailable protection means: the Account
page cannot save, and every user resolves to no own key. A decryption failure (`CryptographicException`, bad
format, unknown version) resolves to no own key and marks the key as unreadable for the Account page.

*Alternative chosen against with the user:* ASP.NET Core Data Protection. Besides its key ring being a file on the
host that is not encrypted at rest by default, and being shared with the OAuth sign-in cookie, its abstractions
live in `Microsoft.AspNetCore.*`, which `Fiszki.Services` may not depend on.

### D8. Two nullable columns on `users`

`OpenRouterKeyEncrypted` (`text`) and `OpenRouterKeyLastFour` (`varchar(4)`), both null when no key is saved.
The last four characters are kept in clear so the Account page can show `sk-or-v1-...ab12` without decrypting;
four characters of a long random key reveal nothing useful. `UpdatedAt` is set when the key is saved or removed
and when the password changes. One migration (`AddUserOpenRouterKey`) with its idempotent script in
`docs/migrations/`.

*Alternative:* a separate settings table, not worth it for two columns.

### D9. Account operations

- `IUserOpenRouterKeyService` (`Fiszki.Services`): `GetAsync(userId)` (last four, readable, protection
  available, state through D3), `SaveAsync(userId, key)` (trim, length check, key check through D3's checker,
  refuse on rejected, otherwise encrypt and store; returns the outcome the spec's messages map to),
  `RemoveAsync(userId)`.
- `IUserService.ChangePasswordAsync(ChangePasswordCommand)` (`UserId`, `CurrentPassword`, `NewPassword`,
  `ConfirmPassword`). Order: validate the command without counting (a validator that shares the registration
  password rule, plus confirmation and "different from current"); look up the user's email; refuse with
  `TooManyAttemptsException` when the email is blocked; verify the current password with BCrypt, on failure
  `RecordFailure` and throw `InvalidCurrentPasswordException`; hash the new password (work factor 12), save,
  `Reset` the email. Nothing is trimmed.
- `IConnectedAppsService.DisconnectAllAsync(userId)` returns the number of apps disconnected (a loop over the
  existing list and disconnect). The Account page calls it only after `ChangePasswordAsync` succeeded and the
  checkbox is checked; a failure there produces the "could not be disconnected" message, the password stays
  changed. The orchestration stays in the website because `Fiszki.Services` cannot see the OAuth code.

### D10. Pages

- `Components/Pages/Account.razor` (`/account`, `[Authorize]`): email, key section, password section. The key
  input is `type="password"` with `autocomplete="off"` and is cleared after each save; password fields are
  cleared after each attempt. Remove uses a confirmation like Connected apps' Disconnect.
- The reason texts for the unavailable states live in one helper in the website, used by the Generate page and
  the Flashcards page so they stay identical.
- `GeneratePage` reads availability in `OnInitializedAsync` and renders either the form or the notice.
  "Create flashcard manually" navigates to `/flashcards?create=manual`.
- `Flashcards.razor` reads availability to disable its two generate buttons, and opens the manual dialog when
  `create=manual` is in the query, then replaces the address without it, so a reload does not reopen it.
- `NavMenu.razor` gets "Account" (`data-testid="nav-account"`) after "Connected apps".

### D11. Startup messages for developers

The website logs, once at startup: a warning when there is no application key and the fake is not on; a warning
when `UseFakeModel` is set outside test mode; a critical entry when the encryption key is invalid, or missing
outside Development and test mode. No message contains a key; page texts never name settings.

### D12. Tests

- **Unit:** key resolution and the no-silent-fallback rule; state mapping from check outcomes; cache lifetimes
  and `Report` with `ManualTimeProvider`; error mapping 401/402/403/429; generation job failure kinds and no
  placeholder cards (rewriting `StartAsync_WhenOpenRouterFails_ShouldFallbackToMockGeneration`); encryption
  round trip, tampering, other user id, wrong key, unknown version; key save outcomes; password change order,
  limiter interplay, rules and no trimming.
- **Integration (`WebApplicationFactory`):** the website and the MCP server start without an OpenRouter key and
  without an encryption key; `IGenerationService` resolves with an empty key (the regression); availability with
  a stubbed OpenRouter handler answering 200, 200 with `limit_remaining: 0`, 401, 402 and a timeout; disconnect
  all with the OAuth test flow.
- **Gherkin (browser):** only scenarios that behave the same with the fake (local) and the real model (CI):
  generation happy path (steps assert the number of cards and non-empty fields, not their text); a seeded user
  whose own key contains `rejected` sees the notice on Generate, the disabled button on Flashcards, and reaches
  the open manual dialog; saving `sk-or-v1-rejected-by-test` is refused; Account page with a fresh account:
  read-only email, password change, wrong current password, disconnect all with the test client; menu order with
  Account. Saving a working key is covered by integration tests only, because CI would need a second real key.

## Risks / Trade-offs

- [The key check adds latency to the first page view of a key every 10 minutes] -> 5-second timeout, `Unknown`
  on timeout, and no check at all for `NotConfigured` or with the fake.
- [`Unknown` is treated as available, so a bad key while OpenRouter is unreachable shows the form] -> the
  generation then fails with the general error, and the next successful check corrects the state.
- [OpenRouter changes the `/key` response] -> an unreadable body is `Unknown`, never a false `Rejected`.
- [An own key saved while OpenRouter was unreachable may be bad] -> it is saved with the "could not be reached"
  message and shown as "Could not be checked"; the first generation reports 401 and marks it rejected.
- [Losing or replacing the encryption key makes saved keys unreadable] -> users see "enter it again"; nothing
  else is lost. In Development without a configured key this happens on every restart; `README.md` explains how
  to set a key in user secrets to avoid it.
- [The fake's `rejected` rule is test-only logic in the product] -> it exists only in the fake, which is
  registered only in test mode.
- [The CI generation scenarios now fail when the CI secret expires] -> intended: today they pass on placeholder
  cards and hide it.
- [Another tab stays logged in after a password change] -> accepted: sessions end on reload, and disconnecting
  apps covers the long-lived access.

## Migration Plan

1. Run the idempotent SQL script of `AddUserOpenRouterKey` against the production database before deploying, as
   for earlier migrations. The columns are nullable, so the running version is unaffected.
2. Add `OpenRouter:UserKeyEncryptionKey` (32 random bytes, base64) to the deployed website's settings. Without
   it the website works and only personal keys are unavailable, so the order is not critical.
3. Deploy. The application key, if set, keeps working for everyone.
4. Rollback: deploy the previous version. It ignores the new columns; saved keys stay encrypted and unused.

## Open Questions

- The cache lifetimes (10 minutes, 1 minute) and the key-check timeout (5 seconds) are starting values; they can
  be tuned after watching the local traces without changing the specs.
