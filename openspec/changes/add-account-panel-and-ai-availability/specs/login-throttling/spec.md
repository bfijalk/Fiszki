# Spec Delta

## MODIFIED Requirements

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
