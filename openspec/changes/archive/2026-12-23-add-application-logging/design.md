# Design

## Context

See proposal.md for why. This change builds on `add-log-export`: its conventions (design D5: source-generated
methods, event id ranges, names, levels), its identifier rules (D6: account id and masked email only; email
addresses only in `Fiszki.Services`), its shared `PageActionFailed` event, and its test factories and privacy
tests (D8). The current state, from an inventory of the code (2026-12-22):

- Every sign-in, on the website and on the OAuth sign-in page, goes through `UserService.LoginAsync`. Every
  failure there calls `LoginAttemptLimiter.RecordFailure`. The limiter starts a block without telling its
  caller.
- `FlashcardService` and `GenerationService` receive the account id with each call. Pages read it from the
  `NameIdentifier` claim of `CustomAuthStateProvider`, which is one per circuit. The `Name` claim of the website
  user and of the OAuth cookie holds the email address.
- OpenIddict answers many OAuth errors itself (invalid code, PKCE mismatch, unknown client, wrong redirect URI),
  before Fiszki's endpoint code runs. It logs them at Information, which `add-log-export` (D4) no longer writes.
- The OAuth rate limiter has no rejection callback. The MCP server's JwtBearer setup has no
  `OnAuthenticationFailed` handler. `ScopeCheckMiddleware` answers 403 without logging.
- Silent catch blocks: `Leaderboard.razor` 151-155 and `Register.razor` 113-116, and in `Flashcards.razor`
  (521, 586, 610, 730, 813) and `GeneratePage.razor.cs` (117, 156, 269) they show a message and log nothing.
  `Account.razor` 349-353 is a password changed while the apps could not be disconnected.
- `SemaphoreRateLimiter` (`RateLimiters.cs`) is not registered anywhere and is used only by tests.
- Found during the inventory and left as they are, since they are not about logging:
  - the Generate page's cancel button stops polling but never calls `GenerationService.CancelAsync`, so the
    job runs to its end;
  - archiving, restoring or deleting a flashcard that is missing, belongs to someone else, or is already in that
    state is a silent no-op, and these cases cannot be told apart;
  - there is no account deletion.

## Goals / Non-Goals

**Goals:**
- From the logs alone, answer what happened, to which account, and why, in every area.
- One event per thing that happened, raised where it happened, so nothing is logged twice at Warning or Error.
- Keep every event within the rules of `add-log-export`, checked by its privacy tests.

**Non-Goals:**
- Fixing the behavior found during the inventory (Context).
- Metrics derived from logs, alerting, an audit trail.
- Logging Blazor circuit start and end (already in the metrics) or every page view (already in the traces).
- Any change to what a user sees.

## Decisions

### D1. Where each event is raised

- **Domain events go in `Fiszki.Services`:** registration, sign-in, throttling, password, own key, flashcards,
  generation, OpenRouter and the MCP lookup by email. The website, the OAuth sign-in page and the MCP server
  share these services, so each event exists once whichever host triggers it. Only these services see email
  addresses, and they mask them (`add-log-export` D6).
- **Protocol and host events go in the hosts:** the OAuth endpoints, handlers and rate limiter, connected apps,
  sign-out (`CustomAuthStateProvider`), MCP authentication, scope check and tool calls, and page errors. These log
  account ids from the `NameIdentifier` or `sub` claim, client ids and tool names, never the `Name` claim.
- **Expected outcomes are not logged by the pages:** validation, throttling, a wrong password, a taken address,
  AI unavailable. The service has logged them already. A page logs only the unexpected exceptions it catches
  (D5).

### D2. Reasons are enum names

Every refusal carries a `{Reason}` field whose value is the name of an enum member (`WrongPassword`,
`UnknownAccount`, `Conflict`). This gives one event per kind of refusal and stable values to filter on in
Grafana. The enum names are part of the event's contract, as the event name is.

### D3. OAuth: one handler for every error response

- An OpenIddict server event handler runs on the events that apply authorization, token and revocation
  responses. When a response carries an error, it logs `OAuthErrorReturned` with the endpoint, the client id and
  the error code. `access_denied`, `login_required` and `consent_required` go at Information and every other
  code at Warning. This covers the errors OpenIddict produces itself and those Fiszki's endpoints return.
- It never logs `error_description`, `error_uri` or any request parameter other than `client_id`.
- Fiszki's own refusals log their reason at Information (`AuthorizationRefused`, `TokenRefused`,
  `RedirectUriRefused`, `ClientMetadataDocumentRefused`). So one refused request gives one Information event with
  the reason and one `OAuthErrorReturned`, never two Warnings.
- The rate limiter gets an `OnRejected` callback that logs `OAuthRateLimited` with the request path, and without
  the caller's IP address, which is personal data and the limiter's partition key.
- *Alternative: lower OpenIddict's level back to Information.* Rejected: its Information logs carry `state` and
  `code_challenge` (`add-log-export` D4).

### D4. MCP server

- `JwtBearerEvents.OnAuthenticationFailed` logs `McpTokenRejected` with the exception type only. A request
  without a token is the normal first step of discovery and is logged at Debug. IdentityModel keeps hiding
  personal data in its messages (its default), and the type alone is enough.
- `RequireActiveUserAsync` logs `McpAccessRefused` (`NoValidSubject`, `InactiveAccount`).
  `ScopeCheckMiddleware` logs `McpScopeMissing` with the tool, the required scope, the account id and the client
  id.
- `FiszkiTools` times each tool with a `Stopwatch` and logs `McpToolCalled` on success. Failures keep their
  `McpToolFailed`. A refused lookup is logged by `UserFlashcardsService`, which knows the address and the reason.
- The client id comes from the access token's `client_id` claim. A task checks that the tokens the website
  issues carry it. If they do not, the website adds the claim to access tokens when it signs in the OAuth
  principal, so the spec holds either way.
  - Checked during implementation (task 6.1): OpenIddict puts `client_id` in the access tokens it issues, so
    nothing is added. The test `AccessTokens_CarryTheClientId_SoTheMcpServerCanLogIt` guards it.

### D5. Pages

- Every `catch (Exception)` in a page logs `PageActionFailed` (from `add-log-export`) with the page, the action
  and the account id when signed in. What the page shows stays as it is.
- The action is a fixed name chosen per handler (`LoadLeaderboard`, `ArchiveFlashcard`,
  `DisconnectAppsAfterPasswordChange`), never input.

### D6. Reads and no-ops at Debug

- Lists, summaries, the leaderboard, generation status polling, key state checks and cache hits are logged at
  Debug or not at all.
- A flashcard change that finds nothing to change is logged at Debug (`FlashcardChangeSkipped`), since the
  service cannot tell a missing card from one already in that state (Context).
- `OpenRouterCompletionStarted` and the chat session details are moved to Debug. The completion event carries
  everything needed.

### D7. Event catalog

An event's id is the start of its range plus its position in the table: the first event of a table is x001, the
second x002, and so on (`ClientMetadataDocumentRefused`, tenth in the OAuth table, is 5010). Events added later
take the next free number of their range. The convention test of `add-log-export` keeps ids and names unique.
"(export)" marks an event `add-log-export` already created; this change keeps its name and checks its fields.

**Startup and configuration (1000):** the database events are declared once in `Fiszki.Services.Hosting.StartupLog`,
which both hosts already use, so the same event keeps one name in both applications (found in `add-log-export`).

| Event | Level | Raised in | Fields |
|---|---|---|---|
| `TestDatabaseUsed` (export) | Information | website `Program.cs`, declared in `Fiszki.Services.Hosting.StartupLog` | |
| `TestDataSeeded` (export) | Information | `TestDataSeeder` | `UserCount`, `FlashcardCount`, `ProgressCount` |
| `DatabaseReachable` (export for the website) | Information | both `Program.cs`, declared once in `StartupLog` | |
| `DatabaseUnreachable` (export for the website) | Error | both `Program.cs`, declared once in `StartupLog` | |
| `DatabaseInitializationFailed` (export) | Critical | website `Program.cs`, declared in `StartupLog` | exception |
| one event per message of `AiGenerationStartup` | as today | `AiGenerationStartup` | as today, no key |
| `OAuthSwitchedOff` | Critical | `OAuthServerSetup` | `Problem` |
| `PreRegisteredClientReady` | Information | `PreRegisteredClientsSeeder` | `ClientId` |
| `PreRegisteredClientFailed` | Error | `PreRegisteredClientsSeeder` | `ClientId`, exception |

**Accounts and sign-in (2000):**

| Event | Level | Raised in | Fields |
|---|---|---|---|
| `UserRegistered` | Information | `UserService` | `UserId`, `MaskedEmail` |
| `RegistrationRefused` | Warning | `UserService` | `Reason` (`InvalidInput`, `EmailTaken`), `MaskedEmail` |
| `UserSignedIn` | Information | `UserService` | `UserId` |
| `SignInRefused` | Warning | `UserService` | `Reason` (`InvalidInput`, `UnknownAccount`, `WrongPassword`, `InactiveAccount`, `Throttled`), `MaskedEmail`, `UserId` when the account exists |
| `SignInThrottlingStarted` | Warning | `LoginAttemptLimiter` | `MaskedEmail` |
| `UserSignedOut` | Information | `CustomAuthStateProvider` | `UserId` |
| `PasswordChanged` | Information | `UserService` | `UserId` |
| `PasswordChangeRefused` | Warning | `UserService` | `UserId`, `Reason` (`InvalidInput`, `UnknownAccount`, `WrongCurrentPassword`, `Throttled`) |
| `OwnKeySaved` | Information | `UserOpenRouterKeyService` | `UserId`, `KeyState` |
| `OwnKeyRefused` | Warning | `UserOpenRouterKeyService` | `UserId`, `Reason` (`Empty`, `TooLong`, `ProtectionUnavailable`, `RejectedByOpenRouter`) |
| `OwnKeyRemoved` | Information | `UserOpenRouterKeyService` | `UserId` |
| `OwnKeyUnreadable` | Warning | `UserOpenRouterKeyService`, `AiGenerationAvailability` | `UserId` |

**Flashcards (3000):**

| Event | Level | Raised in | Fields |
|---|---|---|---|
| `FlashcardCreated` | Information | `FlashcardService` | `UserId`, `FlashcardId` |
| `FlashcardUpdated` | Information | `FlashcardService` | `UserId`, `FlashcardId` |
| `FlashcardArchived` | Information | `FlashcardService` | `UserId`, `FlashcardId` |
| `FlashcardRestored` | Information | `FlashcardService` | `UserId`, `FlashcardId` |
| `FlashcardDeleted` | Information | `FlashcardService` | `UserId`, `FlashcardId` |
| `FlashcardChangeRefused` | Warning | `FlashcardService` | `UserId`, `FlashcardId` when known, `Operation`, `Reason` (`InvalidInput`, `NotFound`, `Conflict`) |
| `FlashcardChangeSkipped` | Debug | `FlashcardService` | `UserId`, `FlashcardId`, `Operation` |

**AI generation and OpenRouter (4000):**

| Event | Level | Raised in | Fields |
|---|---|---|---|
| `GenerationRefused` | Warning | `GenerationService` | `UserId`, `Reason` (`InvalidInput`, `Unavailable`), `AvailabilityState` |
| `GenerationQueued` (export) | Information | `GenerationService` | `JobId`, `UserId`, `SourceLength`, `MaxCards`, `KeySource` |
| `GenerationCompleted` (export) | Information | `GenerationService` | `JobId`, `UserId`, `ProposalCount`, `ElapsedMs` |
| `GenerationFailed` (export) | Warning | `GenerationService` | `JobId`, `UserId`, `FailureKind` |
| `GenerationFailedUnexpectedly` (export) | Error | `GenerationService` | `JobId`, `UserId`, `FailureKind`, exception |
| `GenerationCancelled` (export) | Information | `GenerationService` | `JobId`, `UserId` |
| `ProposalsSaved` | Information | `GenerationService` | `UserId`, `Count` |
| `ProposalsSaveRefused` | Warning | `GenerationService` | `UserId`, `Reason` (`InvalidInput`) |
| `ProposalsGenerated` (export) | Debug | `OpenRouterFlashcardProposalGenerator` | `Count`, `SourceLength` |
| `AiKeyStateReported` | Information | `AiGenerationAvailability` | `Refusal`, `NewState` (never the key or its hash) |
| `OpenRouterCompletionCompleted` | Information | `OpenRouterChatService` | `Model`, `ElapsedMs`, `PromptTokens`, `CompletionTokens`, `TotalTokens`, `FinishReason` |
| `OpenRouterCallRefused` (export) | Warning | `OpenRouterChatService` | `StatusCode`, `ErrorCode`, `CorrelationId` |
| `OpenRouterCallFailed` | Error | `OpenRouterChatService` | `ElapsedMs`, exception |
| `OpenRouterResponseUnreadable` (export) | Error | `OpenRouterChatService` | `ResponseType`, `Length`, `JsonPath`, `LineNumber`, `BytePosition` (never the body or the `JsonException`, whose message quotes it) |
| `OpenRouterCallCancelled` (export) | Debug | `OpenRouterChatService` | `ElapsedMs` |
| `OpenRouterKeyCheckFailed` | Warning | `OpenRouterChatService` | `Reason` (`Timeout`, `Unreachable`, `UnexpectedStatus`, `UnreadableBody`, `NoKeyDetails`), `StatusCode` when there is one |
| `OpenRouterKeyCheckAnswered` | Debug | `OpenRouterChatService` | `StatusCode` (401 and 402; the caller logs the outcome) |
| `OpenRouterAnswerDoesNotMatchSchema` (export) | Error | `OpenRouterChatService` | `SchemaName`, `JsonPath`, `LineNumber`, `BytePosition` |

The Debug events for chat sessions and requests stay as they are. `SemaphoreRateLimiter` is converted as it is,
although nothing uses it, so the analyzers (D8) stay quiet. Removing it is a separate change. Implemented as
`OpenRouterCompletionStarted` (4019), `SystemMessageSet`, `UserMessageAdded`, `AssistantMessageAdded`,
`OpenRouterRequestSent` (4020 to 4023) and the five `RateLimit...` events (4024 to 4028), all at their old levels.

**OAuth and connected apps (5000):**

| Event | Level | Raised in | Fields |
|---|---|---|---|
| `OAuthErrorReturned` | Information or Warning (D3) | OpenIddict response handler | `Endpoint`, `ClientId`, `Error` |
| `AuthorizationCodeIssued` | Information | `AuthorizationEndpoint` | `UserId`, `ClientId`, `Scopes`, `ConsentRemembered` |
| `ConsentGranted` | Information | `AuthorizationEndpoint` | `UserId`, `ClientId`, `Scopes` |
| `ConsentDenied` | Information | `AuthorizationEndpoint` | `UserId`, `ClientId` |
| `AuthorizationRefused` | Information | `AuthorizationEndpoint` | `ClientId`, `Reason` (`InactiveAccount`, `ConsentFormInvalid`), `UserId` when known |
| `TokensIssued` | Information | `TokenEndpoint` | `UserId`, `ClientId`, `GrantType`, `Scopes` |
| `TokenRefused` | Information | `TokenEndpoint` | `ClientId`, `GrantType`, `Reason` (`InactiveAccount`, `NoValidSubject`) |
| `RedirectUriRefused` | Information | `ValidateClientRedirectUriAllowingLoopbackPorts` | `ClientId`, `Reason` (`Missing`, `NotRegistered`) |
| `ClientMetadataDocumentResolved` | Information | `ClientMetadataDocumentResolver` | `ClientId` (fetched, not from the cache) |
| `ClientMetadataDocumentRefused` (export) | Information | `ClientMetadataDocumentResolver` | `ClientId`, `Error` |
| `OAuthRateLimited` | Warning | rate limiter `OnRejected` | `Path` |
| `ConsentPageRefused` | Information | `Consent.razor` | `Reason` (`InvalidLink`, `SignInExpired`, `UnknownClient`), `ClientId` when known |
| `OAuthReturnUrlRefused` | Warning | OAuth `SignIn.razor` | (no value of the address) |
| `AppDisconnected` | Information | `ConnectedAppsService` | `UserId`, `ClientId`, `RevokedTokenCount` |
| `AllAppsDisconnected` | Information | `ConnectedAppsService` | `UserId`, `Count` |
| `AppRevocationIncomplete` | Warning | `ConnectedAppsService` | `UserId`, `ClientId` |
| `OAuthUnavailableRequest` | Debug | availability middleware | `Path` |

**MCP server (6000):**

| Event | Level | Raised in | Fields |
|---|---|---|---|
| `McpTokenRejected` | Warning | JwtBearer `OnAuthenticationFailed` | `Reason` (exception type) |
| `McpAccessRefused` | Warning | `McpAuthenticationSetup` | `Reason` (`NoValidSubject`, `InactiveAccount`), `UserId` when known |
| `McpScopeMissing` | Warning | `ScopeCheckMiddleware` | `UserId`, `ClientId`, `ToolName`, `RequiredScope` |
| `McpToolCalled` | Information | `FiszkiTools` | `ToolName`, `UserId`, `ClientId`, `ElapsedMs` |
| `McpToolFailed` | Error | `FiszkiTools` | `ToolName`, `UserId`, exception |
| `UserFlashcardsLookupRefused` | Warning | `UserFlashcardsService` | `UserId` (caller), `Reason` (`UnknownAccount`, `NotAllowed`), `MaskedEmail` |
| `AdministratorReadUserFlashcards` | Information | `UserFlashcardsService` | `UserId` (administrator), `TargetUserId` |
| `McpTokenMissing` | Debug | JwtBearer `OnChallenge` | (a request without a token, the first step of discovery) |

**Pages (7000):** `PageActionFailed` (export), Error, with `Page`, `Action`, `UserId` when signed in, and the
exception. It is used in every catch block listed in Context.

### D8. Enforcement

- When every statement follows the convention, a root `.editorconfig` raises CA1848 (use the log methods) and
  CA2254 (constant templates) to warnings for C# files. The build of the application projects must show none.
- The convention test of `add-log-export` (unique ids and names, ids in range) covers every new event.

### D9. Tests

- Services: a unit test with `FakeLogger` for each event of `Fiszki.Services`. It checks the event name, the
  level and the fields, and that the masked address appears where expected and the full one never does.
- OAuth: integration tests with the logging factory of `add-log-export` for consent granted and denied, code and
  tokens issued, an invalid code (`OAuthErrorReturned` with `invalid_grant` at Warning), `login_required` at
  Information, a rate-limited request without the IP address, and a disconnected app.
- MCP: integration tests for a tool call, a missing scope, a rejected token and a refused lookup.
- Pages: a test that the Leaderboard page's failure path logs `PageActionFailed`, where a component test is
  practical; otherwise checked by hand with the stack.
- Reads: an integration test that listing flashcards, the leaderboard and generation status polling write no
  record at Information or above.
- The privacy tests of `add-log-export` run over the new events without change. Their flows now produce
  sign-in, registration, key and generation events, and must still find no secret value.

## Risks / Trade-offs

- [An event logs a raw email address] → Email-bearing events exist only in `Fiszki.Services` and use the
  masking method (D1). The privacy tests search every captured record for the full address.
- [OAuth error responses from OpenIddict are missed because the handler is ordered wrongly] → The integration
  tests trigger errors that OpenIddict produces itself (an invalid code) and check `OAuthErrorReturned`.
- [The access tokens carry no `client_id` claim] → Checked in a task; the website adds it if needed (D4).
- [Log volume from user actions] → Information events are one per user action or decision. Reads and polling
  stay at Debug (D6). A browser test run is the check (tasks).
- [Two events for one OAuth refusal] → By design one carries the reason at Information and the other the
  protocol error (D3). There are never two Warnings.
- [Reason enums renamed later break saved searches] → The enum names are part of the event contract (D2).
- [A page's catch block also catches an expected exception] → Pages keep their specific catch blocks for
  expected exceptions before `catch (Exception)`, as today. Only the general block logs.
