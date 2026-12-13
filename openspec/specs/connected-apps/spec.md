# connected-apps Specification

## Purpose

Lets a logged-in user see which outside apps, such as MCP hosts, can read their Fiszki data, and take
that access away.

## Requirements

### Requirement: Connected apps page access
The system SHALL make the `/connected-apps` page available only to logged-in users, protected like the
other logged-in pages.

#### Scenario: Visitor
- **WHEN** a visitor who is not logged in opens `/connected-apps`
- **THEN** the page is not shown, consistent with the other protected pages

#### Scenario: Logged-in user
- **WHEN** a logged-in user opens `/connected-apps`
- **THEN** the page lists the apps connected to that user's account

### Requirement: List of connected apps
The page SHALL list every app the user has allowed and not disconnected, with the app's name, the
domain that published its metadata document, the access it has in plain words and the date it was
allowed. It SHALL list only the current user's apps. With no connected app it SHALL show "No apps are
connected to your account."

#### Scenario: One connected app
- **GIVEN** the user allowed an app named "Claude", whose metadata document is on `claude.ai`, the scopes `leaderboard:read` and `flashcards:read`
- **WHEN** the user opens the Connected apps page
- **THEN** a row shows "Claude", `claude.ai`, read access to the leaderboard and to flashcards, and the date it was allowed

#### Scenario: Another user's apps
- **GIVEN** another user allowed an app
- **WHEN** the current user opens the Connected apps page
- **THEN** that app is not listed

#### Scenario: Nothing connected
- **GIVEN** the user has never allowed an app
- **WHEN** the user opens the Connected apps page
- **THEN** the page shows "No apps are connected to your account."

### Requirement: Disconnect an app
Each listed app SHALL have a Disconnect button that asks for confirmation. On confirmation the system
SHALL revoke the app's authorization and every refresh token issued under it, and SHALL remove the app
from the list. Cancel SHALL change nothing.

#### Scenario: Confirm disconnect
- **WHEN** the user chooses Disconnect for an app and confirms
- **THEN** the app disappears from the list without a reload
- **AND** the app's refresh tokens are no longer accepted

#### Scenario: Cancel disconnect
- **WHEN** the user chooses Disconnect for an app and cancels
- **THEN** the app stays in the list and keeps its access

### Requirement: Access ends after disconnect
After the user disconnects an app, the app SHALL NOT obtain any new access token for that user without a
new sign-in and consent. An access token issued before the disconnect SHALL stop working when it
expires, at most one access token lifetime (`OAuthServerSetup.AccessTokenLifetime`) later.

#### Scenario: App tries to continue
- **GIVEN** the user disconnected an app
- **WHEN** the app tries to get a new access token with its refresh token
- **THEN** it is refused, and the app can continue only after the user signs in and allows it again
