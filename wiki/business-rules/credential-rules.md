---
title: Credential rules
type: business-rule
summary: The rules for email and password at registration, at login, at the OAuth sign-in for connecting an app and at a password change on the Account page, side by side, how they differ, how emails are matched and passwords are stored, the failed-attempt limit, and the gaps that follow (accounts that cannot sign in, trimming, a weak password policy).
tags: [credentials, email, password, policy, validation, registration, login, oauth-sign-in, sign-in, password-change, change-password, current-password, account, uniqueness, bcrypt, trimming, case-insensitive, weak-password, failed-attempts, throttling, blocked, too-many-attempts]
sources:
  - Fiszki.Services/Validation/RegisterUserCommandValidator.cs
  - Fiszki.Services/Validation/LoginCommandValidator.cs
  - Fiszki.Services/Services/UserService.cs
  - Fiszki.Services/Services/LoginAttemptLimiter.cs
  - Fiszki.Services/Exceptions/TooManyAttemptsException.cs
  - Components/Pages/Register.razor
  - Components/Pages/Login.razor
  - Components/Pages/OAuth/SignIn.razor
  - Fiszki.Database/Configurations/UserConfiguration.cs
  - Fiszki.Tests/Services/Validation/ValidatorTests.cs
  - Fiszki.Tests/Services/UserServiceTests.cs
  - Fiszki.Tests/Services/LoginThrottlingTests.cs
  - Fiszki.Tests/Integration/OAuth/SignInPageTests.cs
  - Fiszki.FunctionalTests/Features/Login.feature
  - openspec/specs/oauth-authorization/spec.md
  - openspec/specs/login-throttling/spec.md
  - openspec/specs/account-settings/spec.md
  - Fiszki.Services/Validation/PasswordRules.cs
  - Fiszki.Services/Validation/ChangePasswordCommandValidator.cs
  - Fiszki.Services/Exceptions/InvalidCurrentPasswordException.cs
  - Components/Pages/Account.razor
  - Fiszki.Tests/Services/PasswordChangeTests.cs
  - Fiszki.DatabaseTests/EmailUniquenessTests.cs
  - openspec/specs/user-registration/spec.md
verified_commit: 859cc487957c2cc27606ce0b341d90bef811a48e
confidence: high
---

# Credential rules

## Rule

The rules for the email and the password are not the same when an account is created and when a
user signs in. There are two places to sign in with a Fiszki password: the website's Login page and the
OAuth sign-in page that an outside app (an MCP host) sends the user to, see [[oauth-authorization]].
Both call the same service method, so they apply the same checks. A third place checks the current
password: a password change on the Account page, see [[account-settings]].

| | Registration | Login page | OAuth sign-in (connecting an app) | Password change (Account page) |
|---|---|---|---|---|
| Email | required (not blank), at most 255 characters, **no format check** | required, at most 255 characters, **must be a valid email address** | same as the Login page | not entered: the logged-in user's email, which cannot be changed |
| Password | required, **3 to 128 characters, at least one digit** | required, at most 128 characters, no other rule | same as the Login page | current password required; new password **3 to 128 characters, at least one digit** (the registration rule), confirmed, and different from the current one |
| Spaces at the ends | email **and password** are trimmed by the page | **nothing is trimmed** | **nothing is trimmed** | **nothing is trimmed** |
| Uniqueness / matching | one account per email, ignoring letter case | email matched ignoring letter case | email matched ignoring letter case | the current password is checked against the user's hash |
| Failed-attempt limit | none | yes, per email, see [[login-throttling]] | yes, the **same count** as the Login page | yes, the **same count**: a wrong current password is a failure, a correct one clears the count; a refused new password is not counted |
| Message on failure | list of failed rules; or "An account with this email address already exists." | "Invalid credentials" for a wrong email or password or an inactive account; "Unexpected error. Please try again." for a bad email format; the blocking message while the email is blocked | "Invalid credentials" for a wrong email or password or an inactive account; "Enter your email and password." for an empty field or a bad email format; the blocking message while the email is blocked | "The current password is incorrect."; the failed rule, "Passwords don't match." or "The new password must be different from the current one."; the blocking message while the email is blocked |

Other rules:

- **Password storage.** Only a BCrypt hash (work factor 12) is stored; the plain password is never
  stored or returned. (`Fiszki.Services/Services/UserService.cs` `RegisterAsync`, `ChangePasswordAsync`)
- **One rule for every new password.** Registration and the password change share
  `Fiszki.Services/Validation/PasswordRules.cs` `FiszkiPassword` (since 2026-12-22; before, the rule lived
  only in the registration validator). Backed by: unit tests (`Fiszki.Tests/Services/PasswordChangeTests.cs`
  `NewPasswordBreakingARegistrationRule_IsRefused`, `Fiszki.Tests/Services/Validation/ValidatorTests.cs`
  `RegisterUserCommandValidatorTests`).
- **Email storage.** The email is kept with the letter case the user typed. The comparison for
  duplicates and for login ignores case, in the code and in the database column (a case-insensitive collation),
  see [[user-entity]] (`openspec/specs/user-registration/spec.md`, requirement
  "One account per email address, whatever its letter case").
- **Login does not say what was wrong.** An unknown email and a wrong password give the same message,
  on both sign-in pages.
- **The OAuth sign-in applies the same checks as the Login page.** It accepts the same accounts, gives
  the same message for a wrong email and a wrong password, and refuses an inactive account. Backed by:
  OpenSpec (`openspec/specs/oauth-authorization/spec.md`, requirement "Sign-in during authorization");
  integration test (`Fiszki.Tests/Integration/OAuth/SignInPageTests.cs`
  `WrongPasswordAndUnknownEmail_GetTheSameMessage`, `InactiveAccount_IsRefused`); code
  (`Components/Pages/OAuth/SignIn.razor` `SignInAsync` calls `IUserService.LoginAsync`).
- **Failed attempts are limited per email.** A wrong password, an unknown email and an inactive account
  each count as a failed attempt; when the count reaches `LoginAttemptLimiter.MaxFailures` within
  `LoginAttemptLimiter.Window`, the email is refused for `LoginAttemptLimiter.BlockDuration`, even with
  the correct password, and both pages show `TooManyAttemptsException.UserMessage`. Unknown emails are
  limited the same way, so the limit does not reveal which accounts exist. The two sign-in pages share
  one count. The full rules are in [[login-throttling]]. Backed by: OpenSpec
  (`openspec/specs/login-throttling/spec.md`, requirements "Failed attempts block an email",
  "One limit for every sign-in page" and "Unknown emails are limited the same way"); Gherkin
  (`Fiszki.FunctionalTests/Features/Login.feature`, scenario
  "Too many failed sign-in attempts block the email"); unit test (`Fiszki.Tests/Services/LoginThrottlingTests.cs`
  `EmailWithoutAnAccount_IsLimitedTheSameWay`, `InactiveAccount_CountsAsAFailure`).
- **A bad email format is not counted.** The service checks the format before the limit, so a value
  that is not an email address is rejected without counting as a failure and without being blocked.
  Backed by: code only (`Fiszki.Services/Services/UserService.cs` `LoginAsync`).

## Where it applies

- [[user-registration]]: the registration column.
- [[user-login-and-logout]]: the Login page column.
- [[oauth-authorization]]: the OAuth sign-in column.
- [[login-throttling]]: the failed-attempt limit on both sign-in pages and the password change.
- [[account-settings]]: the password change column.

## Evidence

- Registration rules: `Fiszki.Services/Validation/RegisterUserCommandValidator.cs`
  `RegisterUserCommandValidator`. Tested: valid, empty or blank email, passwords of two characters,
  a password without a digit
  (`Fiszki.Tests/Services/Validation/ValidatorTests.cs` `RegisterUserCommandValidatorTests`).
  **Not tested:** the 255 and 128 maxima.
- Login rules: `Fiszki.Services/Validation/LoginCommandValidator.cs` `LoginCommandValidator`, used by
  `Fiszki.Services/Services/UserService.cs` `LoginAsync` for both sign-in pages.
  Tested: valid, empty email, empty password
  (`Fiszki.Tests/Services/Validation/ValidatorTests.cs` `LoginCommandValidatorTests`).
  **Not tested:** the email format and the maxima.
- Trimming at registration only: `Components/Pages/Register.razor` `HandleRegister` trims; the login
  call in `Components/Pages/Login.razor` `HandleLogin` and the OAuth sign-in in
  `Components/Pages/OAuth/SignIn.razor` `SignInAsync` pass the values as typed.
- Case-insensitive matching: `Fiszki.Services/Services/UserService.cs` `LoginAsync` and
  `RegisterAsync` compare lower-cased emails. The unit test for duplicates uses the exact same address
  (`Fiszki.Tests/Services/UserServiceTests.cs` `RegisterAsync_WithExistingEmail_ShouldThrowConflictException`).
  Letter case is tested against SQL Server: a duplicate in other letter case is refused by the service and by
  the unique index, and sign-in finds the account whatever the letter case
  (`Fiszki.DatabaseTests/EmailUniquenessTests.cs` `RegisteringTheSameAddressInOtherLetterCase_IsRefused`,
  `UniqueIndex_RefusesAnAddressThatDiffersOnlyInLetterCase`, `SignIn_FindsTheAccountWhateverTheLetterCase`).
  The failed-attempt count also ignores letter case (`Fiszki.Services/Services/LoginAttemptLimiter.cs`
  `LoginAttemptLimiter`).
- Password change: `Fiszki.Services/Validation/ChangePasswordCommandValidator.cs`
  `ChangePasswordCommandValidator` and `Fiszki.Services/Services/UserService.cs` `ChangePasswordAsync`
  (rules first, then the block, then the current password). Tested: each rule, the order, spaces kept
  and the limit (`Fiszki.Tests/Services/PasswordChangeTests.cs` `Spaces_AreKeptAsTyped`,
  `RefusedNewPassword_IsNotCounted`, `WrongCurrentPassword_CountsTowardTheSignInLimit`); OpenSpec
  (`openspec/specs/account-settings/spec.md`,
  requirements "Current password is required" and "Rules for the new password").
- Messages on the OAuth sign-in page: `Components/Pages/OAuth/SignIn.razor` `SignInAsync` catches
  `TooManyAttemptsException` (blocking message), `UnauthorizedDomainException` (`WrongCredentialsMessage`,
  "Invalid credentials") and `ValidationException` ("Enter your email and password."). A failed sign-in
  sets no sign-in cookie (`Fiszki.Tests/Integration/OAuth/SignInPageTests.cs`
  `WrongPasswordAndUnknownEmail_GetTheSameMessage`).

## Edge cases

- **An account that cannot sign in.** Registration accepts any non-blank text as an email, but
  both sign-in pages require a valid email format. A user who registers with a value that is not an
  email address is created and logged in once, but can never sign in again: the Login page shows
  "Unexpected error. Please try again." and the OAuth sign-in page "Enter your email and password.".
  Such an account can also never connect an app. (Inferred from the validators and the pages; not
  tested.)
- **A password with spaces at the ends.** The registration page trims the password, the sign-in pages
  do not, so a password typed with a leading or trailing space at registration will not match
  when typed the same way at sign-in. Each such attempt counts as a failed attempt. (Inferred from the
  pages; not tested.) A password **changed** on the Account page keeps its spaces, so it signs in as typed
  (`Fiszki.Tests/Services/PasswordChangeTests.cs` `Spaces_AreKeptAsTyped`).
- **A weak password is accepted.** Three characters with one digit, such as "a12", pass. The
  failed-attempt limit slows down guessing but does not replace a stronger policy.
- **The password confirmation is not enforced.** Only a message is shown when it differs; it is
  never checked on submit, see [[user-registration]].
- **Existing emails are revealed.** The duplicate-email message names the address, so anyone can
  test whether an address has an account. The sign-in pages and the failed-attempt limit do not reveal
  it; the registration page still does.
- **Unexpected errors differ between the two sign-in pages.** The Login page turns any other error into
  "Unexpected error. Please try again."; the OAuth sign-in page catches only the three exceptions above.
  (Code only: `Components/Pages/Login.razor` `HandleLogin`, `Components/Pages/OAuth/SignIn.razor`
  `SignInAsync`.)

## Discrepancies

The historical API plan (api-plan.md in the old `.ai` folder) states a stricter and uniform policy:
a valid email format (RFC 5322) at registration, a password of at least 8 characters with an
upper-case letter, a lower-case letter and a digit, and Argon2id hashing. The code is more relaxed
(3 characters and a digit, no email format at registration) and uses BCrypt. The code comment in the
registration validator calls its rules "relaxed". The code wins.

## Related

- [[database]]
- [[user-registration]]
- [[user-login-and-logout]]
- [[login-throttling]]
- [[oauth-authorization]]
- [[user-entity]]
- [[account-settings]]
