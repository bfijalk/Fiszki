## ADDED Requirements

### Requirement: Startup is logged
At start, each application SHALL log which database it uses and whether that database can be reached. The
website SHALL also log whether AI generation and the OAuth authorization server are available, and the reason
when either is not. A setup that stops a feature from working SHALL be logged at the Error or Critical level.

#### Scenario: Database cannot be reached
- **WHEN** the MCP server starts and its database cannot be reached
- **THEN** it logs an Error saying the database is unreachable

#### Scenario: Test mode
- **WHEN** the website starts in test mode
- **THEN** it logs that it uses the in-memory test database and how many users and flashcards were seeded

#### Scenario: OAuth switched off
- **WHEN** the website starts and its OAuth signing or encryption keys cannot be loaded
- **THEN** it logs a Critical event saying OAuth is switched off and why, without any key material

### Requirement: Sign-in and registration are logged
The website SHALL log at Information a successful registration, sign-in and sign-out with the account id. It
SHALL log at Warning a refused registration or sign-in with its reason, the masked email address and, when the
account exists, the account id; and the start of throttling and each attempt refused by it, with the masked email
address.

#### Scenario: Wrong password
- **WHEN** a user tries to sign in to an existing account with a wrong password
- **THEN** a Warning is logged with the reason "wrong password", the account id and the masked email address,
  and without the password

#### Scenario: Unknown account
- **WHEN** someone tries to sign in with an address that has no account
- **THEN** a Warning is logged with the reason "unknown account" and the masked email address, and without an
  account id

#### Scenario: Throttling starts
- **WHEN** failed sign-ins for one address reach the limit and further attempts are blocked
- **THEN** a Warning is logged that throttling started for the masked email address, and each blocked attempt is
  logged as refused by throttling

#### Scenario: Successful sign-in and sign-out
- **WHEN** a user signs in on the website and later signs out
- **THEN** an Information event is logged for each, with the account id

### Requirement: Account changes are logged
The website SHALL log at Information a changed password and a saved or removed own OpenRouter key, with the
account id and, for a saved key, its state. It SHALL log at Warning a refused password change or key save with
its reason, and a saved key that can no longer be read.

#### Scenario: Password changed
- **WHEN** a user changes their password on the Account page
- **THEN** an Information event is logged with the account id

#### Scenario: Key rejected by OpenRouter
- **WHEN** a user saves an own OpenRouter key that OpenRouter rejects
- **THEN** a Warning is logged with the account id and the reason, and without the key

#### Scenario: Saved key cannot be read
- **WHEN** a user's saved key cannot be decrypted, for example after the encryption key was changed
- **THEN** a Warning is logged with the account id

### Requirement: Flashcard changes are logged
The website SHALL log at Information each flashcard created, edited, archived, restored or deleted, with the
account id and the flashcard id, and at Warning each refused change with its reason. These logs SHALL NOT contain
the text or the tags of a flashcard.

#### Scenario: Flashcard archived
- **WHEN** a user archives one of their flashcards
- **THEN** an Information event is logged with the account id and the flashcard id, and without its text

#### Scenario: Edit refused
- **WHEN** a user's edit of a flashcard is refused because it was changed in the meantime
- **THEN** a Warning is logged with the account id, the flashcard id and the reason

### Requirement: AI generation is logged
The website SHALL log a generation refused because AI is unavailable (Warning, with the availability state), and
a generation queued, completed and cancelled (Information) with the job id, the account id, the length of the
source text, whose key is used, the number of proposals and the duration. It SHALL log a failure by its kind, at
Warning for an expected one and at Error otherwise, and saved proposals with their count.

#### Scenario: Generation completed
- **WHEN** a user generates flashcards and the generation completes
- **THEN** Information events are logged when the job is queued and when it completes, with the job id, the
  account id, the source text's length, the number of proposals and the duration, and without the source text

#### Scenario: Key rejected during generation
- **WHEN** OpenRouter rejects the key used for a generation
- **THEN** a Warning is logged with the job id and the failure kind, without a stack trace

#### Scenario: Unexpected failure
- **WHEN** a generation fails for a reason that is not a known refusal
- **THEN** an Error is logged with the job id, the failure kind and the exception

#### Scenario: Proposals saved
- **WHEN** a user saves the proposals they accepted
- **THEN** an Information event is logged with the account id and the number of flashcards saved

### Requirement: Calls to OpenRouter are logged
The website SHALL log each completed call to OpenRouter at Information with the model, the duration and the
token usage, each call OpenRouter refuses at Warning with the HTTP status and OpenRouter's error code, and each
call that fails otherwise at Error. These logs SHALL NOT contain the prompt or the answer.

#### Scenario: Completed call
- **WHEN** a call to OpenRouter completes
- **THEN** an Information event is logged with the model, the duration and the prompt, completion and total
  token counts

#### Scenario: Refused call
- **WHEN** OpenRouter answers a call with HTTP 429
- **THEN** a Warning is logged with the status and OpenRouter's error code

### Requirement: OAuth decisions are logged
The website SHALL log at Information consent granted or denied and authorization codes and tokens issued, with
the client id, account id, scopes and, for tokens, grant type. It SHALL log every error response of the
authorization server with its endpoint, client id and error code, at Information for `access_denied`,
`login_required` and `consent_required` and at Warning otherwise, and each request refused by the rate limit.

#### Scenario: Consent granted
- **WHEN** a signed-in user allows an AI assistant on the consent page
- **THEN** an Information event is logged with the account id, the client id and the granted scopes

#### Scenario: Invalid authorization code
- **WHEN** a client exchanges an invalid or already used authorization code at the token endpoint
- **THEN** a Warning is logged with the token endpoint, the client id and the error code `invalid_grant`, and
  without the code or the code verifier

#### Scenario: Rate-limited request
- **WHEN** an authorization request is refused by the rate limit
- **THEN** a Warning is logged with the endpoint, and without the caller's IP address

#### Scenario: Client from a metadata document
- **WHEN** a client whose id is the address of a metadata document is used for the first time
- **THEN** an Information event is logged with that client id

### Requirement: Connected app changes are logged
The website SHALL log at Information each connected app a user disconnects, and the disconnection of all their
apps, with the account id, the application and the number of revoked tokens, and at Warning a revocation that did
not succeed.

#### Scenario: App disconnected
- **WHEN** a user disconnects one AI assistant on the Connected Apps page
- **THEN** an Information event is logged with the account id, the application and the number of revoked tokens

### Requirement: MCP requests are logged
The MCP server SHALL log at Warning each refused request with its reason: an invalid token, an inactive account, a
missing scope (with the tool and the scope) or a refused lookup (with the masked email address). It SHALL log
each tool call at Information with the tool, the account id, the client id and the duration, and each failed tool
call at Error.

#### Scenario: Tool call
- **WHEN** an MCP client calls `get_leaderboard` with a valid token
- **THEN** an Information event is logged with the tool name, the account id, the client id and the duration

#### Scenario: Missing scope
- **WHEN** an MCP client calls `get_user_flashcards` with a token that lacks the scope it needs
- **THEN** a Warning is logged with the tool name and the missing scope, and without the token

#### Scenario: Refused lookup
- **WHEN** a regular user asks `get_user_flashcards` for another user's address
- **THEN** a Warning is logged with the caller's account id, the reason and the masked email address

### Requirement: Unexpected errors in pages are logged
When a page of the website catches an exception it did not expect while handling an action, the website SHALL log
an Error with the page, the action, the account id when a user is signed in, and the exception. What the user is
shown SHALL stay as it is.

#### Scenario: Leaderboard cannot be loaded
- **WHEN** loading the leaderboard fails with an unexpected exception
- **THEN** an Error is logged with the page, the action and the exception, and the page shows its usual message

### Requirement: Routine reads are not logged above Debug
Reading data, such as listing flashcards, showing the leaderboard or polling the status of a generation, SHALL
NOT be logged above the Debug level, so that the logs show what changed and what went wrong.

#### Scenario: Browsing
- **WHEN** a signed-in user opens the flashcard list and the leaderboard and waits for a generation to finish
- **THEN** no Information record is written for the reads or for the status checks

### Requirement: Log events have stable names
Every event the applications log themselves SHALL have an event name that is unique across both applications and
that stays the same from one version to the next, so that a search by event name keeps finding the same kind of
event.

#### Scenario: Search by event name
- **WHEN** a developer searches the logs for the event name of refused sign-ins
- **THEN** only refused sign-ins are found, from every place where a sign-in can be refused
