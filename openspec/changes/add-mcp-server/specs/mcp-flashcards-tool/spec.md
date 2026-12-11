# Spec Delta

## Purpose

Lets an MCP host show all flashcards of one Fiszki user, chosen by email, as flip cards, while keeping
each user's flashcards private to that user and to administrators.

## ADDED Requirements

### Requirement: Email as the only input
The `get_user_flashcards` tool SHALL take exactly one required input, `email`. It SHALL find the user by
email ignoring letter case, as the Login page does. An empty email SHALL be refused with the tool error
"An email is required."

#### Scenario: Letter case ignored
- **GIVEN** a user registered as `Jan.Kowalski@example.com`
- **WHEN** that user calls the tool with `jan.kowalski@example.com`
- **THEN** the tool returns that user's flashcards

#### Scenario: Empty email
- **WHEN** the caller calls the tool with an empty email
- **THEN** the result is the tool error "An email is required."

### Requirement: Users read their own flashcards
When the email belongs to the caller, the tool SHALL return the caller's flashcards.

#### Scenario: Own email
- **GIVEN** the caller owns 3 flashcards
- **WHEN** the caller calls the tool with their own email
- **THEN** the result holds those 3 flashcards

#### Scenario: Own email, no flashcards
- **GIVEN** the caller owns no flashcards
- **WHEN** the caller calls the tool with their own email
- **THEN** the result holds an empty list and is not an error

### Requirement: Administrators read anyone's flashcards
When the caller has the role `Admin`, the tool SHALL return the flashcards of any existing user,
active or inactive. The role SHALL be read from Fiszki at the time of each call, so a role change takes
effect on the next call.

#### Scenario: Administrator reads another user
- **GIVEN** the caller has the role `Admin` and another user owns 5 flashcards
- **WHEN** the caller calls the tool with that user's email
- **THEN** the result holds those 5 flashcards

#### Scenario: Role removed
- **GIVEN** an administrator's role was changed to `Basic`
- **WHEN** that user next calls the tool with another user's email
- **THEN** the result is the tool error "No user with this email was found."

### Requirement: Other users' flashcards stay private
When a caller without the role `Admin` gives an email that is not their own, the tool SHALL return the
tool error "No user with this email was found.", exactly as for an email that has no account. The result
SHALL NOT reveal whether that email has an account.

#### Scenario: Foreign email
- **GIVEN** the caller has the role `Basic` and `other@example.com` is another user
- **WHEN** the caller calls the tool with `other@example.com`
- **THEN** the result is the tool error "No user with this email was found."

#### Scenario: Unknown email
- **WHEN** any caller calls the tool with an email that has no account
- **THEN** the result is the tool error "No user with this email was found."

### Requirement: Which flashcards and what they contain
The tool SHALL return all flashcards of the user, active and archived, AI-generated and manual, newest
created first. Each SHALL contain the question, the answer, the source (AI or manual), the tags, the
creation date and the archiving date or none. The result SHALL also give the email asked for and the
numbers of all, active and archived flashcards.

#### Scenario: Mixed flashcards
- **GIVEN** a user owns 2 active AI flashcards and 1 archived manual flashcard
- **WHEN** the tool returns that user's flashcards
- **THEN** the result holds 3 flashcards, newest first, the archived one with its archiving date, and the counts 3 all, 2 active and 1 archived

### Requirement: Size limit
The tool SHALL return at most the 1000 newest flashcards. When the user has more, the result SHALL say
how many flashcards the user has in total and that only the newest 1000 are included.

#### Scenario: More than the limit
- **GIVEN** a user owns 1200 flashcards
- **WHEN** the tool returns that user's flashcards
- **THEN** the result holds the 1000 newest and says the user has 1200 in total

### Requirement: Flashcard view in MCP Apps hosts
The tool SHALL be linked to an MCP App view. In a host that supports MCP Apps, the view SHALL show the
flashcards as a grid of cards with the question on the front and the counts above. Clicking a card SHALL
flip it to the answer and back. Each card SHALL show its source and, if archived, an archived marker.

#### Scenario: Flipping a card
- **GIVEN** the view shows a card with the question "Capital of Poland?"
- **WHEN** the user clicks the card
- **THEN** the card shows the answer, and a second click shows the question again

#### Scenario: Markers
- **WHEN** the view shows an archived AI flashcard
- **THEN** the card shows an AI marker and an archived marker

### Requirement: Filter in the view
The view SHALL let the user show all flashcards, only active ones or only archived ones, without calling
the tool again. All SHALL be the default.

#### Scenario: Only archived
- **GIVEN** the view shows 3 flashcards, 1 of them archived
- **WHEN** the user chooses the archived filter
- **THEN** only the archived flashcard is shown

### Requirement: Flashcard content is shown as text
The view SHALL show the question, the answer and the tags as plain text and SHALL NOT interpret them as
HTML or script. The view SHALL load nothing from outside the server's own resource.

#### Scenario: Markup in a flashcard
- **GIVEN** a flashcard whose question is `<script>alert(1)</script>`
- **WHEN** the view shows it
- **THEN** the card shows those characters literally and no script runs

### Requirement: Text form for hosts without MCP Apps
The result SHALL also contain a text form that a model or a host without MCP Apps can read: the email,
the counts and each flashcard as question and answer with its source and state.

#### Scenario: Host without MCP Apps
- **WHEN** a host that does not support MCP Apps calls the tool
- **THEN** it receives the text form with every returned flashcard's question and answer
