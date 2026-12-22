# Proposal

## Why

Without an OpenRouter API key the website breaks as soon as a user opens Generate: the OpenRouter client
refuses to be created, the page cannot get its generation service, and the whole Blazor connection dies,
so even manual flashcard creation stops working until the page is reloaded. With a wrong or expired key,
or when the AI call fails for any other reason, generation silently returns placeholder cards ("Polish
Word 1", ...) that look like a success and can be saved as real flashcards. Users also cannot bring their
own OpenRouter key or change their password: the application has no account page and never updates a user
after registration.

## What Changes

- **AI availability per user.** The key used for a user is that user's own OpenRouter key when they saved
  one, otherwise the application's key from configuration, otherwise none. A user whose own key is
  rejected is told so; the application's key is not used silently in its place.
- The website knows the state of that key before the user tries to generate: **not configured**,
  **rejected** (wrong, revoked or expired), **no credits**, or **available**. It checks a key with
  OpenRouter's key-information endpoint, remembers the answer for a while, and updates it when a real
  generation call is refused as unauthorized or for lack of credits. When OpenRouter cannot be reached, AI
  generation stays usable.
- **Generate page:** when AI generation is not available it shows why and what the user can do, and a
  "Create flashcard manually" button that opens the existing manual-creation dialog on the Flashcards
  page. The page never fails because of a missing key.
- **Flashcards page:** "Generate More Cards" and "Generate with AI" are disabled, with a short reason,
  when AI generation is not available. The Generate menu item stays.
- **BREAKING (behavior):** placeholder cards are removed. A failed generation (OpenRouter down, timeout,
  too many requests, a response that cannot be read) now shows an error with "Try Again" and "Create
  flashcard manually". The Generate page now shows the error of a failed job, which it ignored until now.
- **Account page** (`/account`, menu item "Account" after "Connected apps") with three parts:
  - the email address, read-only;
  - the user's OpenRouter API key: add, replace or remove it; a new key is checked with OpenRouter before
    it is saved (a rejected key is not saved); the key is stored encrypted and never shown again in full,
    only as `sk-or-v1-...` with its last four characters, together with its state;
  - password change: current password, new password and confirmation; the new password follows the
    registration rules and must differ from the current one; a wrong current password counts toward the
    same failed-attempt limit as sign-in; an "Also disconnect all connected apps" checkbox, checked by
    default, disconnects every connected app after the change.
- Stored user keys are encrypted with a dedicated encryption key from the application's configuration.
  Without it the website keeps working, but saving a personal key is unavailable; a stored key that can
  no longer be decrypted is treated as missing and the user is asked to enter it again. In Development and
  in test mode a missing encryption key is replaced by a temporary one for the life of the process, as the
  OAuth server already does with its keys.
- **Fake AI model for local tests:** in the website's test mode a setting switches generation to a fake
  model that is always available and returns fixed cards, so the browser tests run offline and free.
  Outside test mode the setting is ignored. Local browser test runs (`test-mode.sh`) and the integration
  tests switch it on; the CI pipeline switches it off explicitly and keeps testing with the real key from
  its secret.
- Messages on pages are in English and never name configuration settings; a missing application key is
  reported to developers in the startup log.
- Unchanged: how proposals are reviewed and saved, the manual-creation dialog itself, the email address
  (it cannot be changed), other open browser tabs of the user (they stay logged in until reloaded, as
  sessions already end on reload). Out of scope: retries of AI calls, account deletion, email change,
  showing OpenRouter usage or cost.

## Capabilities

### New Capabilities
- `ai-generation-availability`: which OpenRouter key is used for a user, the states of that key and how
  they are found and updated, what the Generate and Flashcards pages show in each state, what a failed
  generation shows instead of placeholder cards, and the fake model of the Test environment.
- `account-settings`: the Account page: the read-only email, saving, checking, showing and removing the
  user's own OpenRouter key and how it is protected, and changing the password, including disconnecting
  connected apps.

### Modified Capabilities
- `site-navigation`: the logged-in group gains "Account" after "Connected apps", so the menu order and the
  position of the first separator change.
- `login-throttling`: the current-password check of a password change becomes one more place covered by the
  same per-email limit.

## Impact

- **Services (`Fiszki.Services`):** the OpenRouter client takes the API key per request instead of from its
  constructor and can ask OpenRouter about a key; a new availability service resolves the key and its
  state; `GenerationService` uses them, needs the user id in `StartGenerationCommand`, maps 401 and 402
  to key states and drops `GenerateMockProposals`; a fake generator for the Test environment;
  `UserService` gains password change; a small encryption service for user keys. No dependency on
  ASP.NET Core is added there (architecture tests).
- **Database:** new nullable columns on `users` for the encrypted key and its last four characters; one EF
  Core migration. `UpdatedAt` is set when a user changes their key or password.
- **Website:** new `Components/Pages/Account.razor`; changes to the Generate page and its error state, the
  Flashcards page (disabled buttons, a query parameter that opens the manual dialog) and the menu.
  Disconnecting all apps uses the existing `IConnectedAppsService`.
- **MCP server:** it registers the same services; the new settings must not stop it from starting.
- **Configuration:** a new encryption-key setting (required on the deployed website for personal keys;
  optional in Development and test mode, where a temporary key is used without it) and the fake-model
  setting (on in `appsettings.Test.json` for the integration tests and in `test-mode.sh` for local browser
  test runs).
- **CI:** `.github/workflows/ci-cd.yml` switches the fake model off explicitly for the functional tests. The
  browser tests run in the Development environment in test mode and do not load `appsettings.Test.json`
  (see the archived `add-local-observability` design), so the explicit switch also keeps CI on the real
  model if that quirk is ever fixed.
- **Tests:** unit tests for key resolution, states, encryption and password change; integration tests that
  start the website without a key and with stubbed OpenRouter answers; Gherkin scenarios for the
  unavailable state (a seeded user whose own key is rejected), the Account page and password change (each
  on a fresh account, so the seeded users keep their passwords); the existing generation scenarios run on
  the fake model locally. The test that accepted placeholder cards is rewritten.
- **Pages and docs:** the About Technicalities page stops claiming placeholder cards (its existing
  "Only claims the application backs" requirement); `README.md` documents the new settings without
  hosting details. Wiki pages are refreshed by the wiki ingest when the change is archived.
