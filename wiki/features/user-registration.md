---
title: User registration
type: feature
summary: How a visitor creates an account on the Register page: the form that stays disabled until the page is ready so typed text is not lost, the fields, the password mismatch message that does not block registration, the rules for email and password, duplicate emails, automatic login through IUserSession and what is stored.
tags: [registration, register, sign-up, account, email, password, confirm-password, mismatch, duplicate, bcrypt, auto-login, create-account, disabled, form-disabled, page-ready, interactive, prerendering, lost-input, empty-email, user-session, logging]
sources:
  - openspec/specs/user-registration/spec.md
  - Fiszki.FunctionalTests/Features/Register.feature
  - Components/Pages/Register.razor
  - Components/App.razor
  - Components/Pages/Login.razor
  - Authentication/IUserSession.cs
  - Fiszki.ArchitectureTests/LayerTests.cs
  - Fiszki.Services/Interfaces/IUserService.cs
  - Fiszki.Services/Services/UserService.cs
  - Fiszki.Services/Commands/RegisterUserCommand.cs
  - Fiszki.Services/Validation/RegisterUserCommandValidator.cs
  - Fiszki.Tests/Services/UserServiceTests.cs
  - Fiszki.Tests/Services/Validation/ValidatorTests.cs
  - Fiszki.FunctionalTests/Steps/RegisterSteps.cs
  - Fiszki.FunctionalTests/Steps/OAuthSteps.cs
  - docs/TEST_SELECTORS.md
  - Fiszki.Services/Validation/PasswordRules.cs
  - Fiszki.DatabaseTests/EmailUniquenessTests.cs
  - Fiszki.Database/Configurations/UserConfiguration.cs
verified_commit: 859cc487957c2cc27606ce0b341d90bef811a48e
confidence: medium
---

# User registration

## Summary

A visitor creates an account on the Register page (`/register`) with an email, a password and a
password confirmation. The form stays **disabled until the page is ready** (connected to the server), so
nothing the visitor types can be lost. When registration succeeds the user is **logged in automatically**
and sent to the home page. The rules for email and password are collected in [[credential-rules]]; what is
stored is in [[user-entity]]; how the logged-in state is kept is in [[authentication-session]].

## Business rules

For analysts. Each rule says how it is backed: **Gherkin** (a `.feature` scenario), **unit
test**, **OpenSpec** (a requirement in `openspec/specs/user-registration/spec.md`) or **code only** (read
from the implementation, no automated test).

1. **Anyone can register.** The page needs no login. It is reached from the "Create Account"
   button on the Login page; the main menu has no Register link. Backed by: code only
   (`Components/Pages/Login.razor` `create-account-button` points to `/register`; the page has no
   `Authorize` attribute).
2. **The form has three fields:** Email, Password and Confirm Password. Backed by: Gherkin
   (`Fiszki.FunctionalTests/Features/Register.feature`, scenario "Password mismatch shows message").
2a. **The form accepts input only when the page is ready.** The page reaches the browser first as finished
    HTML and only afterwards connects to the server and starts reacting to input. Until then the Email,
    Password and Confirm Password fields and the Register button are disabled; once the page is connected they
    are enabled. No spinner or message explains the wait. "Back to Login" is not disabled by this rule, but
    before the page is ready clicking it does nothing (its click handler also needs the connection) and no
    data is lost. Backed by: OpenSpec
    (`openspec/specs/user-registration/spec.md`, requirement "The register form accepts input only when the page is ready"),
    Gherkin
    (`Fiszki.FunctionalTests/Features/Register.feature`, scenario "Typing right after the page becomes ready creates the account",
    which checks the four elements while the connection is held back) and code
    (`Components/Pages/Register.razor` `RendererInfo.IsInteractive`, `Components/Pages/Register.razor` `NavigateLogin`).
    Back to Login before the page is ready is not tested.
2b. **A value typed in the form is not lost.** The account is created with the email and password shown in
    the fields, also when the visitor starts typing the moment the fields are enabled. This is why rule 2a
    exists: before it, text typed (or autofilled) before the page connected never reached the server and was
    wiped when the page redrew the form from its own empty state, so clicking Register answered "'Email' must
    not be empty." although the field had looked filled. Browsers do not autofill disabled fields, so autofill
    now happens once the fields are enabled. Backed by: OpenSpec
    (`openspec/specs/user-registration/spec.md`, requirement "A value typed in the register form is not lost") and
    Gherkin
    (`Fiszki.FunctionalTests/Features/Register.feature`, scenario "Typing right after the page becomes ready creates the account").
    The history and the autofill remark come from the archived change
    (`openspec/changes/archive/2026-12-13-fix-register-input-before-interactive/proposal.md`,
    `openspec/changes/archive/2026-12-13-fix-register-input-before-interactive/design.md`, Risks); the spec scenario
    "No empty-email error for a filled field" has no test of its own and is covered only through the successful
    registration of that Gherkin scenario.
3. **A mismatch message appears while typing.** When both password fields are filled and differ, the
   text "Passwords don't match." is shown under Confirm Password. Backed by: Gherkin
   (`Fiszki.FunctionalTests/Features/Register.feature`, scenario "Password mismatch shows message").
4. **The mismatch does not stop registration.** Once the page is ready (rule 2a), the Register button is
   disabled only while a request is in progress, never because of a mismatch. The confirmation field is
   never sent to the service, so an account is created with the first password even when the confirmation
   differs. Backed by: code (`Components/Pages/Register.razor` `HandleRegister`) and, for when the button is
   disabled, OpenSpec
   (`openspec/specs/user-registration/spec.md`, requirement "The register form accepts input only when the page is ready").
   The Gherkin scenario only checks that the message appears, not that registering goes ahead.
5. **Email and password are trimmed** of leading and trailing spaces before they are sent. Backed
   by: code only (`Components/Pages/Register.razor` `HandleRegister`). Login does not trim the
   password, see [[credential-rules]].
6. **Rules the service enforces.** The email must not be empty and at most 255 characters; there
   is **no check that it looks like an email address**. The password must be 3 to 128 characters and
   contain at least one digit. Backed by: unit test for a valid account, an empty or blank email, a
   password shorter than 3 characters and a password without a digit
   (`Fiszki.Tests/Services/Validation/ValidatorTests.cs` `RegisterUserCommandValidatorTests`); the
   maximum lengths come from code only
   (`Fiszki.Services/Validation/RegisterUserCommandValidator.cs` `RegisterUserCommandValidator`).
7. **An email can be registered only once, ignoring letter case.** A second registration with the
   same address fails with "An account with this email address already exists.", which the page shows as
   it is; this tells anyone that the address already has an account. Until 2026-12-23 the message named the
   address ("User with email {address} already exists"); it no longer does, because exception messages reach
   the logs (change `add-log-export`). A refused registration is logged as `RegistrationRefused` with the
   masked address, a successful one as `UserRegistered`, see [[application-logging]]. Backed by: unit test for the exact
   same address (`Fiszki.Tests/Services/UserServiceTests.cs` `RegisterAsync_WithExistingEmail_ShouldThrowConflictException`);
   the case-insensitive comparison comes from code
   (`Fiszki.Services/Services/UserService.cs` `RegisterAsync`) and from the database column's case-insensitive
   collation, see [[user-entity]]. It is a requirement (`openspec/specs/user-registration/spec.md`, requirement
   "One account per email address, whatever its letter case", added by change `move-database-to-azure-sql`).
   It is tested against SQL Server: registering `Anna.Nowak@Example.com` after `anna.nowak@example.com` is
   refused with that message, a new address keeps its letter case, and the unique index alone refuses an address
   that differs only in case (`Fiszki.DatabaseTests/EmailUniquenessTests.cs`
   `RegisteringTheSameAddressInOtherLetterCase_IsRefused`, `NewAddress_KeepsTheLetterCaseItWasRegisteredWith`,
   `UniqueIndex_RefusesAnAddressThatDiffersOnlyInLetterCase`).
8. **What the new account looks like.** Role Basic, active, both card counters 0, the email kept
   with the letter case the user typed, and the password stored only as a hash (never the plain
   password, and the hash is not returned to the page). Backed by: unit test
   (`Fiszki.Tests/Services/UserServiceTests.cs` `RegisterAsync_WithValidCommand_ShouldCreateUserSuccessfully`).
   The hash strength (BCrypt, work factor 12) is code only
   (`Fiszki.Services/Services/UserService.cs` `RegisterAsync`).
9. **After success the user is logged in and sent to the home page.** There is no separate login
   step and no redirect to the flashcards. The page sets "Account created" and navigates to `/`.
   Backed by: Gherkin
   (`Fiszki.FunctionalTests/Features/Register.feature`, scenario "Typing right after the page becomes ready creates the account",
   which checks that the browser lands on `/` with the Logout menu item visible), OpenSpec
   (`openspec/specs/user-registration/spec.md`, requirement "A value typed in the register form is not lost") and code
   (`Components/Pages/Register.razor` `HandleRegister`). The "Account created" text is code only.
10. **Errors are shown in a red box.** Failed rules are listed, separated by "; "; a duplicate email
    shows its message; anything else shows "Unexpected error: " and the technical message. Backed by:
    code only (`Components/Pages/Register.razor` `HandleRegister`).
11. **There is no email confirmation, no CAPTCHA and no terms step.** A search of the code finds
    none. Backed by: code only (absence).

## User flow

1. On the Login page the user clicks **Create Account**, or opens `/register`.
2. The form appears at once, but its fields and the Register button stay disabled until the page has
   connected to the server (rule 2a).
3. The user types an email, a password and the confirmation.
4. The user clicks **Register**.
5. On success the user is signed in and lands on the home page; on failure a red message appears.

## Implementation

For developers. Layers and wiring: [[application-layers]].

- **Page:** `Components/Pages/Register.razor` is plain Bootstrap markup with plain `<input>` elements. The
  fields are plain state variables updated on every keystroke (`OnEmailInput`, `OnPasswordInput`,
  `OnPasswordConfirmInput`); `HandleRegister` trims email and password, calls `IUserService.RegisterAsync`,
  and on success calls `IUserSession.MarkUserAsAuthenticated` and navigates to `/`. The page writes the
  typed email and the password length to the server console while typing.
- **Rendering and the disabled form:** the page declares `@rendermode InteractiveServer`, and
  `Components/App.razor` `PageRenderMode` makes every page interactive on the server anyway (except the
  OAuth sign-in and consent pages, see [[oauth-authorization]]). Pages are prerendered: the server sends
  finished HTML, then `blazor.web.js` connects (a `POST /_blazor/negotiate`, then a WebSocket) and the page
  starts handling events. The three inputs carry `disabled="@(!RendererInfo.IsInteractive)"` and the Register
  button `disabled="@(_isSubmitting || !RendererInfo.IsInteractive)"`. `RendererInfo.IsInteractive` (.NET 9 and
  later) is false while prerendering and true once the page runs on the connection, so the prerendered HTML
  has `disabled` and the first interactive render removes it. `back-to-login-button` has no such attribute.
  There is no separate readiness marker: the `disabled` state is the signal, and tests wait on it.
  The archived design (`openspec/changes/archive/2026-12-13-fix-register-input-before-interactive/design.md`,
  decisions D1 and D2) explains the choice. It rejected turning prerendering off, which would leave the page
  empty until it connects and would need a per-page exception to the app-wide render mode. It also rejected
  copying the typed values into the component with JavaScript, which needs more code and has timing problems
  of its own.
- **Login state:** `Authentication/IUserSession.cs` `IUserSession` is the website's interface for changing the
  signed-in user of the current connection (`MarkUserAsAuthenticated`, `MarkUserAsLoggedOut`). Login, Logout and
  the menu use it too, and one object per connection serves it and Blazor's authentication state, see
  [[authentication-session]]. It replaced a cast of `AuthenticationStateProvider` to the concrete provider, which
  `Fiszki.ArchitectureTests/LayerTests.cs` `Blazor_components_do_not_depend_on_a_concrete_authentication_state_provider`
  now forbids.
- **Service:** `Fiszki.Services/Services/UserService.cs` `RegisterAsync` validates the command, looks
  for an existing user by lower-cased email, throws `ConflictException` if found, hashes the password
  with BCrypt (work factor 12), creates the user and returns a DTO without the hash.
- **Validator:** `Fiszki.Services/Validation/RegisterUserCommandValidator.cs`
  `RegisterUserCommandValidator`; the code comment calls the rules "relaxed". The password rule itself is
  `Fiszki.Services/Validation/PasswordRules.cs` `FiszkiPassword` (since 2026-12-22), shared with the
  password change on the Account page, see [[account-settings]]; the rules and messages did not change.
- **Test selectors:** `email-input`, `password-input`, `password-confirm-input`,
  `password-mismatch-message`, `register-button`, `back-to-login-button`, `register-error-alert`,
  `register-success-alert`. `docs/TEST_SELECTORS.md` notes that the first three and `register-button` are
  disabled until the page is ready, so tests wait for them to be enabled (Playwright's fill and click do)
  instead of using fixed delays.

### Test coverage

- **Gherkin:** `Fiszki.FunctionalTests/Features/Register.feature` has two scenarios. Steps are in
  `Fiszki.FunctionalTests/Steps/RegisterSteps.cs`.
  - "Password mismatch shows message": type an email, a password and a different confirmation, and see the
    mismatch message.
  - "Typing right after the page becomes ready creates the account": a Playwright route holds the request
    that starts the page's connection (`/_blazor/negotiate`) for 3 seconds
    (`Fiszki.FunctionalTests/Steps/RegisterSteps.cs` `GivenTheRegisterPageConnectsToTheServerSlowly`), so the
    gap happens on every run and not only on a slow machine. The scenario opens `/register` directly and checks
    that the three fields and the Register button are disabled (`ThenTheRegisterFormShouldBeDisabled`). It fills
    a unique `register-{guid}@example.com`, `Secret123` and the same confirmation as soon as each field is enabled,
    and asserts that the route really held a request, so a changed connection URL fails the scenario instead of
    letting it pass without testing the gap. It then clicks Register and expects `/` with the Logout menu item
    (`nav-logout`) visible (`ThenIShouldBeLoggedInOnTheHomePage`, which reports the error alert if the page
    stays on `/register`). Each run creates a new account in the shared test database. With the page fix
    reverted the scenario fails at the disabled-form check (archived
    `openspec/changes/archive/2026-12-13-fix-register-input-before-interactive/tasks.md`, task 2.2).
- **Other scenarios that register:** the OAuth and Connected apps scenarios create their user through this form
  (`Fiszki.FunctionalTests/Steps/OAuthSteps.cs` `GivenIHaveANewFiszkiAccount`) and type at once after opening
  the page. Before the fix that step failed repeatedly in CI because the typed email was lost (archived
  `openspec/changes/archive/2026-12-13-fix-register-input-before-interactive/proposal.md`); the step is
  unchanged, but Playwright now waits for the enabled fields, so it is a second check of rule 2b.
- **Unit tests:** valid registration, existing email, invalid command, in
  `Fiszki.Tests/Services/UserServiceTests.cs` (the validator is mocked there), and the validator
  rules listed in rule 6.
- **Not tested:** that the mismatch does not block registration, the "Account created" message, Back to Login
  before the page is ready, trimming, the maximum lengths, and the email format (which is not checked at all).
  Letter case in the duplicate check has been tested since 2026-12-23, by the database tests against SQL Server
  (see rule 7).

## Dependencies and side effects

- Creates the account that [[user-login-and-logout]] later signs in. The same email and password are used on
  the OAuth sign-in page when the user connects an AI assistant, see [[oauth-authorization]].
- Marks the user as logged in for the current connection, see [[authentication-session]].
- Registering is not counted by the sign-in limit of [[login-throttling]]: `RegisterAsync` does not use it
  (`Fiszki.Services/Services/UserService.cs` `RegisterAsync`).
- If the page never connects to the server (for example a blocked WebSocket), the form stays disabled and
  Blazor's reconnect message is shown; before the fix the user could type, but registering would fail with an
  empty email. Backed by: the archived design's risks
  (`openspec/changes/archive/2026-12-13-fix-register-input-before-interactive/design.md`); not tested.

## Discrepancies

Older notes disagree with the code. The code wins (see SCHEMA, trust hierarchy).

- **Password policy.** The historical API plan (api-plan.md in the old `.ai` folder) requires at
  least 8 characters with an upper-case letter, a lower-case letter and a digit. The code requires 3
  characters and a digit.
- **Email format.** The API plan requires a valid email format (RFC 5322). The registration code
  only requires a non-empty value.
- **Hashing.** The API plan says Argon2id. The code uses BCrypt.
- **Result of registering.** The API plan says registration returns an access token. Registering returns
  no token and has no HTTP endpoint: the page calls the service directly and keeps the user logged in
  in memory (`Components/Pages/Register.razor` `HandleRegister`), see [[authentication-session]]. The
  access tokens the application issues since OAuth was added go only to AI assistants that the user connects
  after signing in, see [[oauth-authorization]]; registering never issues one.

## Related

- [[database]]
- [[user-login-and-logout]]
- [[credential-rules]]
- [[user-entity]]
- [[authentication-session]]
- [[application-layers]]
- [[oauth-authorization]]
- [[login-throttling]]
- [[glossary]]
- [[account-settings]]
