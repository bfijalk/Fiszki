# Spec Delta

## Purpose

Slows down password guessing by limiting failed sign-in attempts per email on every page where a user
enters their Fiszki password.

## ADDED Requirements

### Requirement: Failed attempts block an email
After 5 failed sign-in attempts for one email within 15 minutes, the system SHALL refuse every sign-in
attempt for that email for 15 minutes from the fifth failure, even with the correct password. Attempts
made while the email is blocked SHALL NOT extend the block. The email SHALL be compared ignoring letter
case.

#### Scenario: Fifth failure blocks the email
- **GIVEN** 4 failed sign-in attempts for `user@example.com` in the last 15 minutes
- **WHEN** a fifth attempt for `User@Example.com` fails
- **THEN** sign-in for `user@example.com` is blocked for 15 minutes

#### Scenario: Correct password while blocked
- **GIVEN** `user@example.com` is blocked
- **WHEN** the user signs in with the correct password
- **THEN** the sign-in is refused with the blocking message

#### Scenario: Block ends
- **GIVEN** `user@example.com` was blocked 15 minutes ago
- **WHEN** the user signs in with the correct password
- **THEN** the sign-in succeeds

#### Scenario: Failures spread over a longer time
- **GIVEN** 4 failed attempts for an email, the first of them 20 minutes ago
- **WHEN** another attempt fails
- **THEN** the email is not blocked, because only 4 failures fall within the last 15 minutes

### Requirement: Blocking message
While an email is blocked, the sign-in page SHALL show "Too many failed sign-in attempts. Try again in
15 minutes." instead of the usual wrong-credentials message.

#### Scenario: Message on the Login page
- **GIVEN** `user@example.com` is blocked
- **WHEN** someone tries to log in with that email on the Login page
- **THEN** the page shows "Too many failed sign-in attempts. Try again in 15 minutes."

### Requirement: One limit for every sign-in page
The limit SHALL apply to the Login page and to the authorization sign-in page. Failed attempts on either
page SHALL count toward the same limit for that email.

#### Scenario: Attempts on both pages add up
- **GIVEN** 3 failed attempts for an email on the Login page and 1 on the authorization sign-in page
- **WHEN** one more attempt fails on either page
- **THEN** the email is blocked on both pages

### Requirement: Unknown emails are limited the same way
The system SHALL count failed attempts and block an email that has no account exactly as it does for an
existing account, so the response does not reveal whether an account exists.

#### Scenario: Email without an account
- **WHEN** 5 sign-in attempts for an email that has no account fail within 15 minutes
- **THEN** the next attempt for that email shows the blocking message

### Requirement: Success resets the count
A successful sign-in SHALL clear the failed attempts counted for that email. The limit of one email SHALL
NOT affect any other email.

#### Scenario: Reset after success
- **GIVEN** 4 failed attempts for an email
- **WHEN** the user signs in successfully and later one attempt fails
- **THEN** the email is not blocked

#### Scenario: Other emails unaffected
- **GIVEN** `user@example.com` is blocked
- **WHEN** another user signs in with their own correct credentials
- **THEN** the sign-in succeeds
