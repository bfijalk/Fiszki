# Proposal

## Why

Once logs can be sent and searched (change `add-log-export`), they still say little about what the
applications do. Nothing is logged when a user signs in, fails to sign in or is throttled, registers, changes a
password or a flashcard, saves proposals, grants or denies consent to an AI assistant, receives tokens, or calls
an MCP tool and is refused. Several pages catch unexpected exceptions and show a message without leaving any
trace. When something goes wrong, the logs cannot answer the basic questions: what happened, to which account,
and why.

## What Changes

- Both applications log the events that describe their work, area by area, following the conventions of
  `add-log-export` (source-generated methods, stable event names, event id ranges, levels, identifiers):
  - **startup and configuration:** the database in use and whether it is reachable, the AI generation setup,
    whether OAuth is available, and the pre-registered OAuth clients;
  - **accounts and sign-in:** registration, sign-in, sign-out, refused sign-ins with their reason, the start of
    throttling, password changes, and changes to the user's own OpenRouter key, including a saved key that can
    no longer be read;
  - **flashcards:** creation, edit, archiving, restoring and deletion, and refused changes;
  - **AI generation:** generations refused, queued, completed, failed and cancelled, saved proposals, and each
    call to OpenRouter with its model, duration and token usage;
  - **OAuth and connected apps:** consent granted or denied, authorization codes and tokens issued, every error
    response of the authorization server with its endpoint, client and error code, rate-limited requests,
    clients registered from metadata documents, and connected apps disconnected;
  - **MCP server:** access refused (invalid token, inactive account, missing scope), each tool call with its
    tool, account, client and duration, refused lookups, and failures;
  - **pages:** every unexpected exception a page catches, with the page and the action.
- Routine reads (lists, the leaderboard, status polling) are logged at most at Debug level, which is not
  written by default.
- Every existing log statement is converted to the conventions, and the analyzers that enforce them become
  warnings.
- What a user sees does not change.

## Capabilities

### New Capabilities
_None._

### Modified Capabilities
- `observability`: adds which events the applications log in each area, at which level and with which
  identifiers, that routine reads are not logged above Debug, and that every event has a stable name.

## Impact

- Code:
  - `Fiszki.Services`: `UserService`, `LoginAttemptLimiter`, `FlashcardService`, `GenerationService`,
    `UserOpenRouterKeyService`, `UserFlashcardsService`, `AiGenerationAvailability`, `OpenRouterChatService`,
    `OpenRouterFlashcardProposalGenerator`, `RateLimiters`.
  - The website: `AiGenerationStartup`, `CustomAuthStateProvider`, the OAuth endpoints, handlers, setup, seeder
    and `ConnectedAppsService`, a new OpenIddict event handler for error responses, the Consent and OAuth
    sign-in pages, and the catch blocks of the Login, Register, Account, Flashcards, Generate, Connected Apps and
    Leaderboard pages.
  - The MCP server: `Program.cs`, `McpAuthenticationSetup`, `ScopeCheckMiddleware` and `FiszkiTools`.
- Configuration: an `.editorconfig` entry that raises CA1848 and CA2254 to warnings.
- Dependencies: none new (`add-log-export` adds the test logger).
- Tests: unit tests with `FakeLogger` for each service's events, and integration tests for the OAuth and MCP
  events and for reads not being logged above Debug. The privacy tests of `add-log-export` keep running over
  the new events.
- Documentation: the wiki is refreshed by the wiki ingest when the change is archived. No README change.
- Depends on `add-log-export` and lands in the same pull request.
