# Tasks

Starts after group 3 of `add-log-export`, whose conventions, masking method, shared `PageActionFailed` event,
logging factories and privacy tests it uses.

## 1. Startup and configuration

- [x] 1.1 Convert the startup logs to the startup events of design D7:
  - `DatabaseReachable` and `DatabaseUnreachable` in both `Program.cs` files;
  - one event per message of `AiGenerationStartup`, with the same levels and texts;
  - `OAuthSwitchedOff` in `OAuthServerSetup`;
  - `PreRegisteredClientReady` and `PreRegisteredClientFailed` in `PreRegisteredClientsSeeder`.

  Check that the events created by `add-log-export` match the catalog's names and fields. Add a website
  integration test: with unusable OAuth keys, `OAuthSwitchedOff` is captured at Critical with its problem and
  without key material (spec requirement "Startup is logged"). Verify `dotnet test Fiszki.Tests` and
  `dotnet test Fiszki.ArchitectureTests` pass.

## 2. Accounts and sign-in

- [x] 2.1 Log the account events of design D7, with the masking method for every address:
  - in `UserService`: `UserRegistered`, `RegistrationRefused`, `UserSignedIn`, `SignInRefused` with each
    reason, `PasswordChanged` and `PasswordChangeRefused`;
  - `SignInThrottlingStarted` in `LoginAttemptLimiter`, when a block starts.

  Add `FakeLogger` unit tests for each outcome:
  - event name, level, reason and account id;
  - the masked address present and the full address absent;
  - a password-like value in the email field gives `(not an email)`.

  Spec requirement "Sign-in and registration are logged", scenarios "Wrong password", "Unknown account" and
  "Throttling starts". Verify `dotnet test Fiszki.Tests` passes.
- [x] 2.2 Log `UserSignedOut` with the account id in `CustomAuthStateProvider.MarkUserAsLoggedOut`, before the
  claims are cleared, using the `NameIdentifier` claim only (design D1); verify with a unit test that signs a user
  in and out and finds `UserSignedIn` then `UserSignedOut` with the same account id (scenario "Successful sign-in
  and sign-out"), and `dotnet test Fiszki.Tests` passes
- [x] 2.3 Convert the logs of `UserOpenRouterKeyService` to `OwnKeySaved`, `OwnKeyRefused` (all four reasons,
  including the three that are silent today) and `OwnKeyRemoved`. Log `OwnKeyUnreadable` where a saved key
  cannot be decrypted, in `UserOpenRouterKeyService.GetAsync` and in `AiGenerationAvailability.ResolveKey`
  (design D7). Add `FakeLogger` tests for each event, including that a distinctive key never appears (spec
  requirement "Account changes are logged"). Verify `dotnet test Fiszki.Tests` passes.

## 3. Flashcards

- [x] 3.1 Log in `FlashcardService`:
  - `FlashcardCreated`, `FlashcardUpdated`, `FlashcardArchived`, `FlashcardRestored` and `FlashcardDeleted`;
  - `FlashcardChangeRefused` for validation, not found and a concurrency conflict;
  - `FlashcardChangeSkipped` at Debug for the silent no-ops.

  Add `FakeLogger` tests for each event, checking that a distinctive front, back and tag text never appears
  (spec requirement "Flashcard changes are logged"). Verify `dotnet test Fiszki.Tests` passes.

## 4. AI generation and OpenRouter

- [x] 4.1 In `GenerationService`:
  - log `GenerationRefused` (validation, AI unavailable with its state), `GenerationQueued` (with the key
    source from the resolved key), `GenerationCompleted` with its duration, `GenerationCancelled`,
    `ProposalsSaved` and `ProposalsSaveRefused`;
  - add the account id to the failure events of `add-log-export`;
  - log nothing above Debug in `GetStatusAsync` (design D6, D7).

  Add `FakeLogger` tests for each event, checking that the source text never appears (spec requirement "AI
  generation is logged"). Verify `dotnet test Fiszki.Tests` passes.
  - Found: the background job set `Generating` unconditionally, so a cancel that came before it started was overwritten; the cancel log's timing made `CancelAsync_WithExistingJob_CancelsTheJob` fail every time. The job now starts generating only from `Queued`. 506 tests pass.
- [x] 4.2 Convert the remaining statements of `OpenRouterChatService`, `OpenRouterFlashcardProposalGenerator` and
  `RateLimiters.cs` to the catalog of design D7:
  - `OpenRouterCompletionCompleted` with token usage and finish reason;
  - `OpenRouterCallFailed`;
  - `OpenRouterKeyCheckFailed` with its reasons, and `OpenRouterKeyCheckAnswered` at Debug;
  - the start and session events at Debug.

  Add `AiKeyStateReported` to `AiGenerationAvailability.Report`. Add tests with the fake HTTP handler for a
  completed call (token counts as fields), a refused call (429 with its error code at Warning) and a failed key
  check (spec requirement "Calls to OpenRouter are logged"). Verify `dotnet test Fiszki.Tests` passes.

## 5. OAuth and connected apps

- [x] 5.1 Add the OpenIddict server event handler of design D3. On the authorization, token and revocation
  response events it logs `OAuthErrorReturned` with the endpoint, `client_id` and error code: Information for
  `access_denied`, `login_required` and `consent_required`, Warning otherwise, never `error_description` or
  other parameters. Add an `OnRejected` callback to the OAuth rate limiter that logs `OAuthRateLimited` with the
  path and without the IP address. Add integration tests with the website logging factory:
  - an invalid authorization code at the token endpoint gives `invalid_grant` at Warning, with neither the code
    nor the verifier in any record;
  - `prompt=none` without a session gives `login_required` at Information;
  - a request over the rate limit gives `OAuthRateLimited` without the test client's address.

  Spec requirement "OAuth decisions are logged", scenarios "Invalid authorization code" and "Rate-limited
  request". Verify `dotnet test Fiszki.Tests` passes.
- [x] 5.2 Log the decisions of design D7 where they are made:
  - in `AuthorizationEndpoint`: `AuthorizationCodeIssued`, `ConsentGranted`, `ConsentDenied` and
    `AuthorizationRefused`;
  - `TokensIssued` and `TokenRefused` in `TokenEndpoint`;
  - `RedirectUriRefused` in the redirect URI handler;
  - `ClientMetadataDocumentResolved` in the resolver;
  - `ConsentPageRefused` in `Consent.razor`;
  - `OAuthReturnUrlRefused` in the OAuth `SignIn.razor`;
  - `OAuthUnavailableRequest` at Debug in the availability middleware.

  Add integration tests over the existing OAuth flow: consent granted, then the code and tokens issued, with
  account id, client id, scopes and grant type as fields; consent denied; a client resolved from a metadata
  document. Spec requirement "OAuth decisions are logged", scenarios "Consent granted" and "Client from a
  metadata document". Verify `dotnet test Fiszki.Tests` passes.
- [x] 5.3 Log `AppDisconnected`, `AllAppsDisconnected` and `AppRevocationIncomplete` in `ConnectedAppsService`,
  using the client id rather than the internal application id and counting the revoked tokens (design D7). Add an
  integration test that disconnects an app after a completed OAuth flow and finds `AppDisconnected` with the
  revoked token count (spec requirement "Connected app changes are logged"). Verify `dotnet test Fiszki.Tests`
  passes.

## 6. MCP server

- [x] 6.1 Check that the access tokens the website issues carry a `client_id` claim. If they do not, add it to
  the access token's claims when the website signs in the OAuth principal (design D4). Verify by decoding a token
  from the OAuth integration tests and recording the result in design D4.
- [x] 6.2 Log the MCP events of design D7:
  - `McpTokenRejected` in a JwtBearer `OnAuthenticationFailed` handler (exception type only), and a request
    without a token at Debug;
  - `McpAccessRefused` in `RequireActiveUserAsync`;
  - `McpScopeMissing` in `ScopeCheckMiddleware`;
  - `McpToolCalled` with a `Stopwatch` in `FiszkiTools`, with `McpToolFailed` kept;
  - in `UserFlashcardsService`, `UserFlashcardsLookupRefused` with its reason and the masked address, and
    `AdministratorReadUserFlashcards` converted.

  Add integration tests in `Fiszki.McpServer.Tests` for a tool call, a missing scope, an expired or invalid token
  and a refused lookup, each checking its fields and that neither the token nor the full address appears (spec
  requirement "MCP requests are logged"). Verify `dotnet test Fiszki.McpServer.Tests` passes.
  - Done; MCP 65 passed. `UserFlashcardsServiceTests.BasicUser_ForeignEmail_...` expected no log at all for a refused lookup; it now checks that the answer is still the same for a foreign and an unknown address while the two refusals are logged with their reasons and masked addresses only. A request without a token is logged at Debug as `McpTokenMissing` (6008).

## 7. Pages

- [x] 7.1 Log `PageActionFailed` with a fixed action name and the account id in each general catch block:
  - `Leaderboard.razor` 151-155;
  - `Register.razor` 113-116;
  - `Flashcards.razor` 521, 586, 610, 730 and 813;
  - `GeneratePage.razor.cs` 117, 156 and 269;
  - `Account.razor` 349-353 (password changed, apps not disconnected).

  Keep what each page shows unchanged (design D5). Verify that `grep -n "catch (Exception" -A3` over
  `Components/Pages` shows a `PageActionFailed` call in every general catch block, that the solution builds, and
  that a forced failure of the leaderboard load (for example the database stopped while the website runs with
  PostgreSQL) writes the event (spec requirement "Unexpected errors in pages are logged").
  - Done: every general catch block of the pages logs `PageActionFailed` (checked by a script over `Components/Pages`). The Flashcards and Generate pages got a `ValidationException` catch before the general one, so an expected validation refusal (already logged by the service) is not an Error; what they show is unchanged. Forced failure: the Release build with a connection string to a database that does not exist, a sign-in through the UI with Playwright. The page showed its usual message, and Loki got `PageActionFailed` (Error, `Page=Login`, `Action=SignIn`, `PostgresException`) and, at startup, `DatabaseUnreachable`. The developer's PostgreSQL was not stopped.
- [x] 7.2 Add an integration test with the website logging factory: list a user's flashcards, read the
  leaderboard, and poll a generation's status several times through the services. No record at Information or
  above comes from these reads (spec requirement "Routine reads are not logged above Debug"). Verify
  `dotnet test Fiszki.Tests` passes.

## 8. Enforcement and end-to-end check

- [x] 8.1 Add a root `.editorconfig` entry that raises CA1848 and CA2254 to warnings for C# files (design D8),
  and convert any statement still reported. Verify that `dotnet build Fiszki.sln --configuration Release` shows
  no CA1848 or CA2254 warning in the application projects, and that the convention test of `add-log-export`
  passes with every new event (spec requirement "Log events have stable names").
  - Done: the Release build of the solution and of the browser tests shows no CA1848 or CA2254 warning, no plain `LogXxx(...)` call is left in the application projects, and the same `.editorconfig` does report both rules on a deliberate violation (checked in a scratch project). The convention test passes over 86 events.
- [x] 8.2 With the stack running and the website started by `test-mode.sh`, run the browser tests. In Grafana's
  Logs view:
  - find sign-in, registration, flashcard, generation and OAuth events by event name;
  - check that the run wrote no Information record for page views or status polling;
  - open a `SignInRefused` record and its trace.

  Verify by noting in this task the counts per event name, and any event the catalog expects that did not
  appear.
  - Run on 2026-12-23, 10:05 to 10:15 UTC, against a test-mode website (Release build on a spare port, port 5000 being held by the macOS AirPlay Receiver) sending to the stack: 54 passed, 1 skipped, 0 failed. Loki got 143 records with an event name from that instance: UserSignedIn 52, UserRegistered 13, FlashcardCreated 12, FlashcardArchived 7, TokensIssued 7, SignInRefused 7, AuthorizationCodeIssued 6, ConsentGranted 6, FlashcardDeleted 4, PasswordChanged 3, AllAppsDisconnected 2, AppDisconnected 2, FlashcardRestored 2, GenerationQueued 2, GenerationCompleted 2, UserSignedOut 2, OAuthErrorReturned 2, PasswordChangeRefused 2, ProposalsSaved 1, OwnKeyRefused 1, SignInThrottlingStarted 1, and the startup events (TestDatabaseUsed, TestDataSeeded, FakeModelUsed, OwnKeyProtectionTemporary, PreRegisteredClientReady). Without an event name there were only three `Microsoft.Hosting.Lifetime` startup lines, and no Information record about page views or status polling. A `SignInRefused` record (`Throttled`, `bl***@example.com`) opened its trace in Tempo: the `Event onclick` span of the sign-in click.
  - Expected events that did not appear: none from the areas the browser tests exercise. The MCP server, page errors and OAuth rate limiting are not part of the browser tests; they are covered by the integration tests and the forced failure of task 7.1.
- [x] 8.3 Run `dotnet test` for `Fiszki.Tests`, `Fiszki.McpServer.Tests` and `Fiszki.ArchitectureTests`, and
  confirm that all pass, the privacy tests of `add-log-export` included
  - Fiszki.Tests 520 passed, Fiszki.McpServer.Tests 65 passed, Fiszki.ArchitectureTests 19 passed, the privacy tests of both hosts included.

## Workflow follow-up

- Same pull request as `add-log-export`. Archive this change after `add-log-export`, since both change the
  `observability` spec.
- As the last step of the archive, run the wiki ingest in its "After archive" mode for both changes.
