# login-throttling Specification

## Purpose

Slows down password guessing by limiting failed sign-in attempts per email on every page where a user
enters their Fiszki password.

## Requirements

### Requirement: Failed attempts block an email
When the number of failed sign-in attempts for one email within a time window reaches a limit, the system
SHALL refuse every sign-in attempt for that email for a block period counted from the failure that reached
the limit, even with the correct password. The limit, the window and the block period are the constants
`MaxFailures`, `Window` and `BlockDuration` of `LoginAttemptLimiter`. Attempts made while the email is
blocked SHALL NOT extend the block. The email SHALL be compared ignoring letter case.

#### Scenario: The failure that reaches the limit blocks the email
- **GIVEN** one failed sign-in attempt fewer than the limit for `user@example.com` within the window
- **WHEN** another attempt for `User@Example.com` fails
- **THEN** sign-in for `user@example.com` is blocked for the block period

#### Scenario: Correct password while blocked
- **GIVEN** `user@example.com` is blocked
- **WHEN** the user signs in with the correct password
- **THEN** the sign-in is refused with the blocking message

#### Scenario: Block ends
- **GIVEN** `user@example.com` was blocked and the block period has passed
- **WHEN** the user signs in with the correct password
- **THEN** the sign-in succeeds

#### Scenario: Failures spread over a longer time
- **GIVEN** one failed attempt fewer than the limit for an email, the first of them older than the window
- **WHEN** another attempt fails
- **THEN** the email is not blocked, because fewer failures than the limit fall within the window

### Requirement: Blocking message
While an email is blocked, the sign-in page SHALL show the blocking message
`TooManyAttemptsException.UserMessage`, which says that there were too many failed sign-in attempts and
how long to wait, instead of the usual wrong-credentials message.

#### Scenario: Message on the Login page
- **GIVEN** `user@example.com` is blocked
- **WHEN** someone tries to log in with that email on the Login page
- **THEN** the page shows the blocking message

### Requirement: One limit for every sign-in page
The limit SHALL apply to the Login page, to the authorization sign-in page and to the current-password check
of a password change on the Account page. Failed attempts on any of them SHALL count toward the same limit for
that email. While the email is blocked, a password change SHALL be refused with the blocking message even with
the correct current password. A correct current password SHALL clear the count, as a successful sign-in does.

#### Scenario: Attempts on both pages add up
- **GIVEN** failed attempts for an email on the Login page and on the authorization sign-in page that together are one fewer than the limit
- **WHEN** one more attempt fails on either page
- **THEN** the email is blocked on both pages

#### Scenario: Wrong current password counts
- **GIVEN** failed sign-in attempts for the user's email that are one fewer than the limit
- **WHEN** the user enters a wrong current password on the Account page
- **THEN** the email is blocked on the Login page, the authorization sign-in page and the Account page

#### Scenario: Password change while blocked
- **GIVEN** the user's email is blocked
- **WHEN** the user tries to change the password with the correct current password
- **THEN** the password stays the same and the Account page shows the blocking message

#### Scenario: Correct current password clears the count
- **GIVEN** one failed attempt fewer than the limit for the user's email
- **WHEN** the user changes the password with the correct current password and later one sign-in attempt fails
- **THEN** the email is not blocked

### Requirement: Unknown emails are limited the same way
The system SHALL count failed attempts and block an email that has no account exactly as it does for an
existing account, so the response does not reveal whether an account exists.

#### Scenario: Email without an account
- **WHEN** as many sign-in attempts as the limit fail within the window for an email that has no account
- **THEN** the next attempt for that email shows the blocking message

### Requirement: Success resets the count
A successful sign-in SHALL clear the failed attempts counted for that email. The limit of one email SHALL
NOT affect any other email.

#### Scenario: Reset after success
- **GIVEN** one failed attempt fewer than the limit for an email
- **WHEN** the user signs in successfully and later one attempt fails
- **THEN** the email is not blocked

#### Scenario: Other emails unaffected
- **GIVEN** `user@example.com` is blocked
- **WHEN** another user signs in with their own correct credentials
- **THEN** the sign-in succeeds
