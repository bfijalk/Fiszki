# Proposal

## Why

The Register page is first sent to the browser as plain HTML and only afterwards connects to the server
and starts reacting to input. Anything typed (or autofilled) in that gap is lost: the page never
receives it, and when it connects it draws the form again from its own empty state, so the typed text
disappears. A user who started typing early and clicks **Register** gets "'Email' must not be empty."
(checked locally with the connection held for 3 s: email and passwords typed before it came up were
cleared, and Register listed all four empty-field errors). The functional tests hit this gap: the pull request
of `run-functional-tests-only-on-pull-requests` failed in four attempts in a row, 2 to 4 scenarios each time,
all in the step `Given I have a new Fiszki account` (`Fiszki.FunctionalTests/Steps/OAuthSteps.cs:41`),
which opens `/register` and types at once. The application log of those runs shows "Password changed" and
"HandleRegister clicked" without "Email changed".

## What Changes

- The Email, Password and Confirm Password fields and the **Register** button of the Register page are
  **disabled until the page is ready** (connected to the server and reacting to input). Once ready they
  behave as today: the button is disabled only while a registration is in progress.
- A typed value can no longer be lost: the user cannot type before the page is ready, and anything typed
  once it is ready reaches the page.
- **Back to Login** is not changed.
- A functional scenario delays the page's connection to the server and checks that the form is disabled
  until it connects, and that an account created right after that is created with the typed email.

Out of scope: the Login page (MudBlazor fields; its Login button stays disabled until the page sees both
fields filled, so it does not send an empty email), the OAuth sign-in and consent pages (plain forms that
post to the server, no connection needed), a loading indicator or message, and the fixed waits in the
`RegisterPage` page object.

## Capabilities

### New Capabilities
- `user-registration`: the Register page form; this change adds its first requirement, that the form
  accepts input only once the page is ready, so no typed value is lost.

### Modified Capabilities

None. No existing spec describes registration (`openspec list --specs`: flashcard-archiving, leaderboard,
mcp-*, site-navigation, wiki-*). The `mcp-flashcards-tool` spec only uses a registered user as test data.

## Impact

- **UI:** `Components/Pages/Register.razor` (the `disabled` attribute of three inputs and the Register
  button).
- **Tests:** a new scenario in `Fiszki.FunctionalTests/Features/Register.feature` with its steps; the
  OAuth and Connected apps scenarios need no change, because Playwright waits for a field to be enabled
  before filling it.
- **CI:** the functional tests run only on pull requests (change `run-functional-tests-only-on-pull-requests`,
  merged as #38 after its fifth attempt passed), so every pull request until this fix is merged can fail
  in the same step.
- **Wiki:** `wiki/features/user-registration.md` rule 4 says the Register button is disabled only while a
  request is in progress; the wiki is refreshed by wiki-ingest after archive.
