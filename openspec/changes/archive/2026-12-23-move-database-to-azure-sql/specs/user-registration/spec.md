## ADDED Requirements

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
