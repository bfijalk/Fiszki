# user-registration Specification

## Purpose

Defines how a visitor creates an account on the Register page, so that what they type in the form is
exactly what the account is created with.

## Requirements

### Requirement: The register form accepts input only when the page is ready
The system SHALL keep the Email, Password and Confirm Password fields and the Register button of the
Register page disabled until the page is ready to react to input, and enable them once it is. After
that, the Register button SHALL be disabled only while a registration is in progress.

#### Scenario: Form disabled while the page is not ready
- **GIVEN** a visitor opens the Register page
- **WHEN** the page is shown but not yet ready to react to input
- **THEN** the Email, Password and Confirm Password fields and the Register button are disabled

#### Scenario: Form enabled once the page is ready
- **GIVEN** a visitor opened the Register page
- **WHEN** the page becomes ready to react to input
- **THEN** the Email, Password and Confirm Password fields and the Register button are enabled

#### Scenario: Back to Login stays available
- **WHEN** a visitor opens the Register page, whether or not it is ready
- **THEN** the Back to Login button is not disabled by this rule

### Requirement: A value typed in the register form is not lost
The system SHALL create the account with the email and password shown in the fields when the visitor
clicks Register, including when the visitor started typing as soon as the fields became enabled.

#### Scenario: Registering right after the page becomes ready
- **GIVEN** a visitor opened the Register page and its connection to the server was slow
- **WHEN** the visitor fills in a new email, a valid password and the same confirmation as soon as the fields are enabled, and clicks Register
- **THEN** an account with that email is created, the visitor is logged in and sent to the home page

#### Scenario: No empty-email error for a filled field
- **GIVEN** a visitor filled in the Email field with a new address and the password fields with a valid password
- **WHEN** the visitor clicks Register
- **THEN** the page does not show "'Email' must not be empty."

### Requirement: One account per email address, whatever its letter case
The system SHALL NOT create an account for an email address that differs from the address of an existing
account only in letter case. The account SHALL keep the letter case it was registered with.

#### Scenario: Same address in other letter case
- **GIVEN** an account exists for `anna.nowak@example.com`
- **WHEN** a visitor registers with `Anna.Nowak@Example.com`
- **THEN** no second account is created and the Register page shows "An account with this email address already exists."

#### Scenario: Letter case kept
- **WHEN** a visitor registers with `Anna.Nowak@Example.com` and no account exists for that address in any letter case
- **THEN** the account is created with the address `Anna.Nowak@Example.com`
