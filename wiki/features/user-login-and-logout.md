---
title: User login and logout
type: feature
summary: How a user signs in on the Login page and signs out, what the screens and messages do, the temporary block after too many failed attempts, which pages need a login and where a visitor is sent, how long the login lasts, and what the code does not have (password reset, account lock, remember me).
tags: [login, logout, sign-in, sign-out, authentication, credentials, invalid-credentials, inactive, too-many-attempts, blocked, throttling, rate-limit, brute-force, navigation-menu, protected-pages, login-redirect, not-authorized, session, user-session, connected-apps, logging]
sources:
  - Fiszki.FunctionalTests/Features/Login.feature
  - Fiszki.FunctionalTests/Features/Leaderboard.feature
  - Fiszki.FunctionalTests/Features/OAuthAuthorization.feature
  - Fiszki.FunctionalTests/Features/Navigation.feature
  - Components/Pages/Login.razor
  - Components/Pages/Logout.razor
  - Components/Layout/NavMenu.razor
  - Authentication/IUserSession.cs
  - Components/Routes.razor
  - Components/Pages/Flashcards.razor
  - Components/Pages/GeneratePage.razor
  - Components/Pages/Leaderboard.razor
  - Components/Pages/ConnectedApps.razor
  - Program.cs
  - Fiszki.Services/Interfaces/IUserService.cs
  - Fiszki.Services/Services/UserService.cs
  - Fiszki.Services/Services/LoginAttemptLimiter.cs
  - Fiszki.Services/DependencyInjection.cs
  - Fiszki.Services/Exceptions/TooManyAttemptsException.cs
  - Fiszki.Services/Commands/LoginCommand.cs
  - Fiszki.Services/Validation/LoginCommandValidator.cs
  - Fiszki.Services/Exceptions/UnauthorizedDomainException.cs
  - Fiszki.Tests/Services/UserServiceTests.cs
  - Fiszki.Tests/Services/LoginThrottlingTests.cs
  - Fiszki.Tests/Services/Validation/ValidatorTests.cs
  - Fiszki.Tests/Integration/OAuth/OAuthAvailabilityTests.cs
  - Fiszki.FunctionalTests/Steps/LoginSteps.cs
  - Fiszki.FunctionalTests/Steps/DynamicLoginSteps.cs
  - docs/TEST_SELECTORS.md
  - Components/Pages/Account.razor
  - Authentication/CustomAuthStateProvider.cs
  - Fiszki.FunctionalTests/Features/FlashcardGeneration.feature
verified_commit: 4ff449cb51120d79e1fba0f028fe9959aa465f9d
confidence: high
---

# User login and logout

## Summary

A visitor signs in on the Login page (`/login`) with an email and a password and lands on the
Flashcards page. After too many failed attempts the email is blocked for a while. The user signs out
with the Logout button in the menu or by opening `/logout`. The login lasts only as long as the browser
connection to the application. The rules for email and password are in [[credential-rules]], the
failed-attempt limit in [[login-throttling]], and how the logged-in state is kept and how pages are
protected in [[authentication-session]]. Signing in to connect an outside app (an MCP host) happens on
a different page and does not log into the website, see [[oauth-authorization]].

## Business rules

For analysts. Each rule says how it is backed: **Gherkin** (a `.feature` scenario), **unit
test**, **integration test**, or **code only** (read from the implementation, no automated test).

### Login

1. **The Login button needs both fields.** It is disabled while the email or the password is empty
   or only spaces, and while a sign-in is running (the label then reads "Signing in..."). Backed by:
   Gherkin
   (`Fiszki.FunctionalTests/Features/Login.feature`, scenario "Login button disabled when fields empty" and
   `Fiszki.FunctionalTests/Features/Login.feature`, scenario "Login button enabled when both fields filled").
2. **Wrong email and wrong password look the same.** Both give the message "Invalid credentials", so
   the screen does not reveal which one was wrong. The email is matched ignoring letter case. Backed
   by: unit test
   (`Fiszki.Tests/Services/UserServiceTests.cs` `LoginAsync_WithInvalidEmail_ShouldThrowUnauthorizedException`,
   `Fiszki.Tests/Services/UserServiceTests.cs` `LoginAsync_WithInvalidPassword_ShouldThrowUnauthorizedException`);
   the letter-case matching is from code
   (`Fiszki.Services/Services/UserService.cs` `LoginAsync`).
3. **An inactive account cannot sign in**, even with the correct password, and the user sees
   "Invalid credentials". The service's own message "Account inactive" is never shown. The check
   happens after the password is verified. Nothing in the application deactivates an account. Backed
   by: unit test for refusing an inactive user
   (`Fiszki.Tests/Services/UserServiceTests.cs` `LoginAsync_WithInactiveUser_ShouldThrowUnauthorizedException`);
   the displayed text is from code (`Components/Pages/Login.razor` `HandleLogin`).
4. **Success signs the user in and opens the Flashcards page.** The user is marked as logged in for
   this connection and sent to `/flashcards`. Backed by: Gherkin, indirectly: almost every other
   scenario starts by logging in with a test user
   (`Fiszki.FunctionalTests/Steps/DynamicLoginSteps.cs` `WhenILoginWithMyTestUser`); unit test for the
   service result
   (`Fiszki.Tests/Services/UserServiceTests.cs` `LoginAsync_WithValidCredentials_ShouldReturnUserDto`).
5. **A text that is not an email address gets a vague error.** The service requires an email format
   when logging in, but the page treats that failure as unexpected and shows "Unexpected error. Please
   try again.", not "Invalid credentials". Because registering does not check the email format, an
   account can exist that can never sign in, see [[credential-rules]]. Such an attempt is not counted
   toward the failed-attempt limit, because the format is checked first. Backed by: code only
   (`Components/Pages/Login.razor` `HandleLogin`, `Fiszki.Services/Services/UserService.cs` `LoginAsync`).
6. **Other errors show "Unexpected error. Please try again."** and the technical error is written to
   the server console. Backed by: code only (`Components/Pages/Login.razor` `HandleLogin`).
7. **Too many failed attempts block the email for a while.** When failed sign-ins for one email reach
   a limit within a time window, every sign-in for that email is refused for a block period, even with
   the correct password, and the page shows a blocking message
   (`Fiszki.Services/Exceptions/TooManyAttemptsException.cs` `UserMessage`) instead of "Invalid
   credentials". The limit, window and block period are the constants `MaxFailures`, `Window` and
   `BlockDuration` of `Fiszki.Services/Services/LoginAttemptLimiter.cs` `LoginAttemptLimiter`. A wrong
   password, an unknown email and an inactive account all count as failures; a successful sign-in
   clears the count; other emails are not affected; the OAuth sign-in page shares the same count. The
   full rule set is in [[login-throttling]]. Backed by: Gherkin
   (`Fiszki.FunctionalTests/Features/Login.feature`, scenario
   "Too many failed sign-in attempts block the email"); unit test (`Fiszki.Tests/Services/LoginThrottlingTests.cs`
   `CorrectPasswordWhileBlocked_IsRefusedWithTheBlockingMessage`, `EmailWithoutAnAccount_IsLimitedTheSameWay`,
   `InactiveAccount_CountsAsAFailure`, `SuccessResetsTheCount`).

### Logout

8. **Logout clears the login and goes to the home page.** The menu button (shown only when logged in)
   opens the `/logout` page, which clears the login and goes on to the home page. There is no confirmation,
   except on the Generate page while a generation runs or selected flashcards are not saved: there the page
   asks first, and "Stay" keeps the user logged in (see [[ai-flashcard-generation]]). Backed by: code
   (`Components/Layout/NavMenu.razor` `Logout`, `Components/Pages/Logout.razor` `OnInitialized`); Gherkin for the
   Generate page case only (`Fiszki.FunctionalTests/Features/FlashcardGeneration.feature`, scenario "Logout with selected proposals asks first").
   Until 2026-12-24 the menu button logged out before navigating, so a page could not ask first.

### Access and the menu

9. **Five pages need a login:** Flashcards (`/flashcards`), Generate (`/generate`), Leaderboard
   (`/leaderboard`), Connected apps (`/connected-apps`, see [[connected-apps]]) and Account (`/account`,
   where the user also changes their password, see [[account-settings]]). The other pages
   (Home, How to Start, Examples, About Technicalities, About Me, Login, Logout, Register, and the OAuth
   sign-in and consent pages) are open; see [[site-navigation]].
   Backed by: code only (`Components/Pages/Flashcards.razor` `Authorize`,
   `Components/Pages/GeneratePage.razor` `Authorize`,
   `Components/Pages/Leaderboard.razor` `Authorize`, `Components/Pages/ConnectedApps.razor` `Authorize`,
   `Components/Pages/Account.razor` `Authorize`), plus the tests in rule 10.
10. **Opening a protected page's address without a login leads to the Login page.** A direct visit
    (typed address, reload, outside link) is redirected by the server to `/login`. After signing in, the
    user always lands on `/flashcards`, not on the page first asked for. Only when the user is already
    on the site and moves to a protected page without a new page load does the framework's default
    "not authorized" message appear instead, because the routing component defines no custom message
    and no redirect; the menu hides those links from visitors, so this is rare. Backed by: Gherkin for
    the redirect (`Fiszki.FunctionalTests/Features/Leaderboard.feature`, scenario
    "Leaderboard page requires login"); integration test (`Fiszki.Tests/Integration/OAuth/OAuthAvailabilityTests.cs`
    `TheWebsiteStillServesItsPages`, for `/connected-apps`); code only for the landing page
    (`Components/Pages/Login.razor` `HandleLogin`) and the default message (`Components/Routes.razor`
    `AuthorizeRouteView`; the exact text was not checked by running the application). How it works is
    in [[authentication-session]].
11. **The menu changes with the login.** Logged out, it shows "Login". Logged in, it shows Flashcards,
    Generate, Leaderboard, Connected apps, Account and Logout. Home, How to Start, Examples, About Technicalities
    and About Me are always shown. Backed by: Gherkin
    (`Fiszki.FunctionalTests/Features/Navigation.feature`, scenarios "Menu order for a visitor" and
    "Menu order for a logged-in user"); the order is in [[site-navigation]].
12. **The login lasts only as long as the connection (circuit).** Reloading the page or opening a new
    tab starts a new connection and signs the user out, and so does a connection that is lost for good.
    There is no "remember me" and no cookie login. See [[authentication-session]]. Backed by: code only
    (the state lives in a per-connection object); how long a dropped connection is kept is framework
    behavior and was not checked.
13. **The website login and the sign-in for an outside app are separate.** Signing in on the OAuth
    sign-in page to connect an app does not log into the website, and being logged into the website
    does not skip that sign-in. Backed by: Gherkin
    (`Fiszki.FunctionalTests/Features/OAuthAuthorization.feature`, scenarios
    "Signing in for an app does not log into the website" and
    "Logging into the website does not skip the sign-in for an app"). The app sign-in is described in
    [[oauth-authorization]].
14. **There is no password reset, no email confirmation and no account lock.** A search of the code
    finds none. A logged-in user can change their password on the Account page, which needs the current
    password, see [[account-settings]]. The block in rule 7 is not an account lock: it is temporary, it applies to an email
    (with or without an account), it changes nothing in the database, and it lives in the application's
    memory. Backed by: code only (absence; `Fiszki.Services/Services/LoginAttemptLimiter.cs`
    `LoginAttemptLimiter`).

## User flow

1. The user opens `/login`, or opens the address of a protected page and is sent to `/login`.
2. The user types email and password; the Login button becomes enabled.
3. The user clicks **Login**. On success the Flashcards page opens; on failure a red message shows
   ("Invalid credentials", "Unexpected error. Please try again." or, after too many failures, the
   blocking message).
4. To leave, the user clicks **Logout**; the home page opens.

## Implementation

For developers. Layers and wiring: [[application-layers]].

- **Login page:** `Components/Pages/Login.razor` (MudBlazor form). `HandleLogin` builds a
  `LoginCommand` from the raw email and password (no trimming), calls `IUserService.LoginAsync`, and
  on success calls `IUserSession.MarkUserAsAuthenticated` (the login state, see [[authentication-session]])
  and navigates to `/flashcards`. It catches, in this order, `TooManyAttemptsException` (shows the
  exception's message, which is `TooManyAttemptsException.UserMessage`, in an alert with test id
  `login-blocked-alert`), `UnauthorizedDomainException` (message "Invalid credentials", test id
  `login-error-alert`) and every other exception (message "Unexpected error. Please try again.").
- **Service:** `Fiszki.Services/Services/UserService.cs` `LoginAsync` validates the command, then
  refuses a blocked email with `TooManyAttemptsException` before looking at the password, finds the
  user by lower-cased email, verifies the BCrypt hash, then checks the active flag, and returns a DTO.
  Unknown user and wrong password both throw `UnauthorizedDomainException` with the message
  "Invalid credentials"; an inactive user throws it with "Account inactive". Each of these three
  failures is recorded with `ILoginAttemptLimiter.RecordFailure`; success calls `Reset`.
- **Limiter:** `Fiszki.Services/Services/LoginAttemptLimiter.cs` `LoginAttemptLimiter`, registered as a
  singleton in `Fiszki.Services/DependencyInjection.cs` `AddFiszkiServices`, so the Login page and the
  OAuth sign-in page share it. Details in [[login-throttling]].
- **Validator:** `Fiszki.Services/Validation/LoginCommandValidator.cs` `LoginCommandValidator`
  (email required, valid format, at most 255 characters; password required, at most 128).
- **Logout:** `Components/Layout/NavMenu.razor` `Logout` navigates to `/logout`; `Components/Pages/Logout.razor`
  `OnInitialized` calls `IUserSession.MarkUserAsLoggedOut` and navigates to `/`.
- **Redirect to `/login`:** the default cookie scheme's login path in `Program.cs`, see
  [[authentication-session]].
- **Test selectors:** `email-input`, `password-input`, `login-button`, `create-account-button`,
  `login-error-alert`, `login-blocked-alert`, `nav-login`, `nav-logout` (listed in `docs/TEST_SELECTORS.md`).

### Test coverage

- **Gherkin:** `Fiszki.FunctionalTests/Features/Login.feature` checks that the Login button is
  disabled with empty fields and enabled with both filled, and that repeated failures with one email end
  in the blocking message. That scenario uses a new random email on every run, so no seeded user is ever
  blocked (`Fiszki.FunctionalTests/Steps/LoginSteps.cs` `WhenIFailToLogInTimesWithANewEmail`,
  `ThenIShouldSeeTheSignInBlockedMessage`). Signing in itself is exercised as a setup step of other
  scenarios, which log in with a dynamically created test user.
- **A misleading step name:** the step "I should be redirected to the Flashcard Generation page"
  (`Fiszki.FunctionalTests/Steps/LoginSteps.cs` `ThenIShouldBeRedirectedToFlashcardGenerationPage`)
  passes when the address is any of `/flashcards`, `/generate`, `/home` or `/dashboard`. After a real
  login the application opens `/flashcards`.
- **Unit tests** (`Fiszki.Tests/Services/UserServiceTests.cs`): valid login, unknown email, wrong
  password, inactive user; validator tests for a valid login, an empty email and an empty password;
  the failed-attempt limit in `Fiszki.Tests/Services/LoginThrottlingTests.cs`.
- **Integration test:** the redirect of a protected page to `/login`
  (`Fiszki.Tests/Integration/OAuth/OAuthAvailabilityTests.cs` `TheWebsiteStillServesItsPages`).
- **Not tested:** the "Invalid credentials" and "Unexpected error" texts shown by the page, the
  email-format failure, logout, the default "not authorized" message inside a connection, and the
  session ending on reload.

## Dependencies and side effects

- Needs an account made by [[user-registration]].
- Signing in lets the user reach [[ai-flashcard-generation]], [[manual-flashcard-creation]],
  [[flashcard-deletion]], [[leaderboard]] and [[connected-apps]], which read the user id from the
  login, see [[authentication-session]].
- A failed attempt also counts against the same email on the OAuth sign-in page, and the other way
  round, see [[login-throttling]].
- **Logs.** A sign-in is logged as `UserSignedIn` with the account id; a refused one as `SignInRefused` with the reason (`InvalidInput`, `UnknownAccount`, `WrongPassword`, `InactiveAccount`, `Throttled`), the masked address and, when the account exists, its id; the start of a block as `SignInThrottlingStarted`; signing out as `UserSignedOut` (`Fiszki.Services/Services/UserService.cs` `LoginAsync`, `Authentication/CustomAuthStateProvider.cs` `MarkUserAsLoggedOut`). No password and no full address is logged. An unexpected failure on the Login page is `PageActionFailed`. See [[application-logging]].

## Discrepancies

Older notes disagree with the code. The code wins (see SCHEMA, trust hierarchy).

- **Tokens and endpoints.** The historical API plan (api-plan.md in the old `.ai` folder) describes
  `POST /users/login` returning an access token with an expiry, sent as a bearer token
  on every request. The code has no tokens and no HTTP endpoint for the website login: the page calls
  the service directly and the login is kept in memory for the connection. The only tokens are those
  the OAuth server gives to outside apps, see [[oauth-authorization]].
- **Credential rules.** See [[credential-rules]] for the different password and email policy.

## Related

- [[user-registration]]
- [[credential-rules]]
- [[login-throttling]]
- [[user-entity]]
- [[authentication-session]]
- [[site-navigation]]
- [[oauth-authorization]]
- [[connected-apps]]
- [[application-layers]]
- [[glossary]]
- [[account-settings]]
