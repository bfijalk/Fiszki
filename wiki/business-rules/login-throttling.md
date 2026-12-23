---
title: Failed sign-in limit (login throttling)
type: business-rule
summary: The limit on failed sign-in attempts per email, shared by the Login page, the OAuth sign-in page and the current-password check of a password change - reaching it blocks the email for a set time even with the right password, unknown emails count the same, success resets the count, and the count lives in memory per app instance.
tags: [login-throttling, throttling, failed-login, failed-attempts, failed-sign-in, brute-force, password-guessing, lockout, account-lock, blocked, block, too-many-attempts, sign-in, login, oauth-sign-in, password-change, current-password, account, security, limiter, logging]
sources:
  - openspec/specs/login-throttling/spec.md
  - openspec/changes/archive/2026-12-13-add-oauth-authorization-server/design.md
  - Fiszki.Services/Services/LoginAttemptLimiter.cs
  - Fiszki.Services/Interfaces/ILoginAttemptLimiter.cs
  - Fiszki.Services/Exceptions/TooManyAttemptsException.cs
  - Fiszki.Services/Services/UserService.cs
  - Fiszki.Services/DependencyInjection.cs
  - Fiszki.Services/Validation/LoginCommandValidator.cs
  - Components/Pages/Login.razor
  - Components/Pages/OAuth/SignIn.razor
  - Fiszki.Tests/Services/LoginThrottlingTests.cs
  - Fiszki.Tests/Helpers/ManualTimeProvider.cs
  - Fiszki.FunctionalTests/Features/Login.feature
  - Fiszki.FunctionalTests/Steps/LoginSteps.cs
  - Fiszki.Tests/Services/PasswordChangeTests.cs
  - Components/Pages/Account.razor
  - Fiszki.FunctionalTests/Features/Account.feature
verified_commit: 093e88ab30eeef6948c48d9d461eac98b16e2019
confidence: medium
---

# Failed sign-in limit (login throttling)

This page is `confidence: medium` because it cites `openspec/specs/login-throttling/spec.md`, which is not
committed yet. The limit, the time window and the block time are named by their code constants; their
values are deliberately not repeated in this wiki.

## Rule

Failed sign-in attempts are counted **per email**, and too many of them block that email for a while,
on every page where a user types a Fiszki password.

- **What counts as a failure:** an unknown email, a wrong password, or the correct password of an
  inactive account. A request that fails validation (an empty field, or a text that is not an email
  address) is refused before the limiter is asked and does not count.
- **Which email:** the count ignores letter case and surrounding spaces, so `User@Example.com` and
  `user@example.com` share one count (the account lookup itself also ignores letter case).
- **The limit:** when the failures within the last `LoginAttemptLimiter.Window` reach
  `LoginAttemptLimiter.MaxFailures`, the email is blocked for `LoginAttemptLimiter.BlockDuration`,
  counted from the failure that reached the limit. The count then starts again from zero.
- **While blocked:** every sign-in for that email is refused **before the password is checked**, even
  with the correct password, and the page shows the blocking message
  `TooManyAttemptsException.UserMessage` (too many failed sign-in attempts, and how long to wait) instead
  of "Invalid credentials". Attempts made while blocked are not counted and do not extend the block.
- **Success resets:** a successful sign-in clears the failures counted for that email. One email's
  failures or block never affect another email.
- **Unknown emails are treated alike:** an email without an account is counted and blocked exactly as
  an existing one, so the limit does not reveal whether an account exists.
- **One limit for every page that checks a password:** the Login page, the OAuth sign-in page and the
  current-password check of a password change on the Account page use the same count, so failures on all
  of them add up and a block applies on all of them. A wrong current password is a failure; while the
  email is blocked the change is refused with the blocking message even with the correct current password;
  a correct current password clears the count like a successful sign-in. A new password that breaks a rule
  is refused before the current password is checked and does not count (since change
  `add-account-panel-and-ai-availability`, archived on 2026-12-22).

## Where it applies

- [[user-login-and-logout]]: the Login page (`/login`) shows the blocking message in its own alert
  (`login-blocked-alert`) instead of the usual error alert (`login-error-alert`).
- [[oauth-authorization]]: the OAuth sign-in page (`/oauth/signin`), used when an outside app connects,
  shows it in `oauth-signin-blocked-alert`.
- [[account-settings]]: the password change shows the blocking message in `password-message`.
- The two sign-in pages call the same service method (`LoginAsync`), the password change its own
  (`ChangePasswordAsync`); both consult one shared limiter. Registration does not go through it, and the MCP
  server, which registers the services too, never signs anyone in.

## Evidence

- **Requirements:** the limit, the window, the block and not extending it
  (`openspec/specs/login-throttling/spec.md`, requirement "Failed attempts block an email"); the message
  (`openspec/specs/login-throttling/spec.md`, requirement "Blocking message"); every page, the password change
  included (`openspec/specs/login-throttling/spec.md`, requirement "One limit for every sign-in page"); unknown
  emails (`openspec/specs/login-throttling/spec.md`, requirement "Unknown emails are limited the same way");
  reset and independence of emails (`openspec/specs/login-throttling/spec.md`, requirement "Success resets the count").
- **The limiter:** `Fiszki.Services/Services/LoginAttemptLimiter.cs` `LoginAttemptLimiter` keeps, per
  normalized email (`Key`), a queue of failure times and an optional block end. `IsBlocked` compares the
  block end with the clock; `RecordFailure` does nothing while blocked, drops failures older than
  `Window` (`DropOldFailures`), adds the new one and sets the block when `MaxFailures` is reached;
  `Reset` forgets the email. The interface is `Fiszki.Services/Interfaces/ILoginAttemptLimiter.cs`
  `ILoginAttemptLimiter`.
- **Registration:** `Fiszki.Services/DependencyInjection.cs` `AddFiszkiServices` registers the limiter
  as a **singleton** and `TimeProvider.System` as its clock (tests inject a manual clock).
- **The sign-in:** `Fiszki.Services/Services/UserService.cs` `LoginAsync` validates the command, then
  throws `TooManyAttemptsException` if the email is blocked, then records a failure for an unknown
  email, a wrong password or an inactive account, and calls `Reset` on success.
- **The password change:** `Fiszki.Services/Services/UserService.cs` `ChangePasswordAsync` validates the
  command, throws `TooManyAttemptsException` if the user's email is blocked, records a failure and throws
  `InvalidCurrentPasswordException` for a wrong current password, and calls `Reset` after storing the new
  password. Tested by `Fiszki.Tests/Services/PasswordChangeTests.cs`
  `WrongCurrentPassword_CountsTowardTheSignInLimit`, `WhileBlocked_EvenTheCorrectCurrentPasswordIsRefused`,
  `CorrectCurrentPassword_ClearsTheCount`, `RefusedNewPassword_IsNotCounted`.
- **The message:** `Fiszki.Services/Exceptions/TooManyAttemptsException.cs` `UserMessage`, shown by
  `Components/Pages/Login.razor` `HandleLogin` and `Components/Pages/OAuth/SignIn.razor` `SignInAsync`,
  which catch the exception before their other error handling (without that catch the Login page would
  show "Unexpected error. Please try again.").
- **Unit tests:** `Fiszki.Tests/Services/LoginThrottlingTests.cs` `LoginThrottlingTests`, through the
  real `LoginAsync` with a manual clock (`Fiszki.Tests/Helpers/ManualTimeProvider.cs`): reaching the
  limit ignoring letter case and the block ending after `BlockDuration` (the class's first and third
  tests), `CorrectPasswordWhileBlocked_IsRefusedWithTheBlockingMessage`,
  `AttemptsWhileBlocked_DoNotExtendTheBlock`, `FailuresSpreadOverALongerTime_DoNotBlock`,
  `EmailWithoutAnAccount_IsLimitedTheSameWay`, `InactiveAccount_CountsAsAFailure`,
  `SuccessResetsTheCount`, `OtherEmailsAreUnaffected`.
- **Browser test:** (`Fiszki.FunctionalTests/Features/Login.feature`, scenario "Too many failed sign-in attempts block the email")
  fails to log in with a fresh email up to the limit, tries once more and expects the blocking message;
  a fresh email per run keeps the seeded test users from ever being blocked
  (`Fiszki.FunctionalTests/Steps/LoginSteps.cs` `WhenIFailToLogInTimesWithANewEmail`).

## Edge cases

- **The failure that reaches the limit still says "Invalid credentials".** The block starts with that
  failure, but its own answer is the usual message; the blocking message appears from the next attempt
  (`Fiszki.Services/Services/UserService.cs` `LoginAsync`; the browser scenario above).
- **The window edge.** A failure exactly `Window` old no longer counts (`DropOldFailures`).
- **The message always states the full block time,** even when less of the block remains, because
  `TooManyAttemptsException.UserMessage` is a fixed text. Its duration is written into the text, not
  read from `BlockDuration`; they agree at this commit, but changing the constant would not change the
  message.
- **Anyone can block someone else's email** by failing on purpose with it; the owner then cannot sign in
  on either page until the block ends.
- **An inactive account counts failures even with the right password,** because the active check comes
  after the password check and counts as a failure (`LoginThrottlingTests` `InactiveAccount_CountsAsAFailure`).
- **Memory.** Entries are removed on success and, once many emails are tracked (a private threshold,
  `PruneThreshold`), entries with nothing left to remember are dropped; there is no other cleanup
  (`Fiszki.Services/Services/LoginAttemptLimiter.cs` `Prune`).
- **Not tested:** that failures on the Login page and the OAuth sign-in page add up (spec scenario
  "Attempts on both pages add up"); it holds by construction, because both pages call `LoginAsync` and
  the limiter is one singleton. The blocking message on the OAuth sign-in page has no test either.

## Trade-offs (archived design)

From decision D8 and the risks of the archived design
(`openspec/changes/archive/2026-12-13-add-oauth-authorization-server/design.md`); all are accepted there.

- **In memory, per app instance.** A restart clears every count and every block, so an attacker gets a
  fresh set of attempts after a restart. Each instance counts on its own, so with several instances an
  attacker gets the limit once per instance; the design names scaling out as the point to revisit this.
- **A victim's email can be blocked** for `BlockDuration`; accepted as the cost of any per-account limit,
  because the block is short and does not grow with repeated blocks.
- **It does not fix the weak password policy** (see [[credential-rules]]): it makes guessing slower,
  not impossible.
- **Rejected alternatives.** A per-address rate limit in ASP.NET Core cannot see the Login page's
  sign-in, which travels over the Blazor connection and not as an HTTP request. Counters in the `users`
  table would survive restarts, but need a migration and cannot cover emails without an account, which
  the spec requires.

## Logging

The start of a block is logged as `SignInThrottlingStarted` with the masked address, and each attempt refused
while blocked as `SignInRefused` with the reason `Throttled`; neither names the limit or the duration
(`Fiszki.Services/Services/LoginAttemptLimiter.cs` `RecordFailure`). A password change refused by the block is
`PasswordChangeRefused` with the same reason. See [[application-logging]].

## Related

- [[user-login-and-logout]]
- [[oauth-authorization]]
- [[credential-rules]]
- [[authentication-session]]
- [[user-entity]]
- [[account-settings]]
