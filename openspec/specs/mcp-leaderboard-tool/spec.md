# mcp-leaderboard-tool Specification

## Purpose

Lets an MCP host show a Fiszki user the leaderboard and their own place in it, with the same ranking,
points and masking as the leaderboard page.

## Requirements

### Requirement: Same ranking as the leaderboard page
The `get_leaderboard` tool SHALL rank users, compute points, flashcards, archived flashcards and
learning progress, and break ties exactly as the leaderboard capability requires. For the same data it
SHALL return the same positions and numbers as the leaderboard page.

#### Scenario: Matches the page
- **GIVEN** a user sees position 4 with 9 points on the leaderboard page
- **WHEN** the same user calls `get_leaderboard` and nothing changed in between
- **THEN** the tool reports the same user at position 4 with 9 points

### Requirement: Page input
The tool SHALL take one optional integer input, `page`, which defaults to 1. It SHALL return 30 users per
page, and a page outside the valid range SHALL be moved to the nearest valid page.

#### Scenario: Default page
- **WHEN** the caller calls `get_leaderboard` without input
- **THEN** the result holds positions 1 to 30, or fewer when fewer users are active

#### Scenario: Page past the end
- **GIVEN** the ranking has 2 pages
- **WHEN** the caller asks for page 9
- **THEN** the result is page 2 and says it is page 2 of 2

### Requirement: Result content
Each row SHALL contain the position, the masked email, the points, the flashcards, the archived
flashcards, the learning progress and whether the row is the caller's. The result SHALL also give the
page number, the number of pages and of users, and the caller's position, points and the gap to the
user directly above, or that the caller leads.

#### Scenario: Caller not on the page
- **GIVEN** the caller is at position 40
- **WHEN** the caller asks for page 1
- **THEN** no row on page 1 is marked as the caller's, and the result still gives the caller's position 40, points and gap to position 39

### Requirement: Only masked emails
The tool SHALL show every user, the caller included, only by the masked email that the leaderboard page
uses. It SHALL never return a full email address.

#### Scenario: Caller's own row
- **WHEN** the caller's row is on the returned page
- **THEN** it shows the caller's masked email and is marked as the caller's, without the full address

### Requirement: Readable text form
The result SHALL contain a structured form for clients and a short text form that a person or a model can
read: the caller's position and points and the rows of the page as lines.

#### Scenario: Text form
- **WHEN** the caller calls `get_leaderboard`
- **THEN** the result's text names the caller's position and points and lists each row with position, masked email and points

### Requirement: Leaderboard view in MCP Apps hosts
The tool SHALL be linked to an MCP App view. In a host that supports MCP Apps, the view SHALL show a
summary of the caller's place above a table of the returned page.

#### Scenario: Showing a result
- **WHEN** a host that supports MCP Apps shows a `get_leaderboard` result
- **THEN** the view shows the caller's summary first and the table of the page under it

### Requirement: Caller summary in the leaderboard view
The summary SHALL give the caller's position, points, flashcards, learned flashcards and learning
progress. It SHALL also say that the caller leads the ranking, or give the masked email of the user
directly above with the gap in points, or say that this user has the same points and reached them first.

#### Scenario: Gap to the user above
- **GIVEN** the caller is at position 3 with 48 points and the user at position 2 has 54 points
- **WHEN** the view shows the result
- **THEN** the summary shows position 3, 48 points, the masked email of the user at position 2 and a gap of 6 points

#### Scenario: Caller leads
- **GIVEN** the caller is at position 1
- **WHEN** the view shows the result
- **THEN** the summary says the caller leads the ranking and names no user above

### Requirement: Table in the leaderboard view
The table SHALL show each row's position, masked email, points, flashcards, learned flashcards and
learning progress, SHALL mark the caller's row, and SHALL say which page of how many it shows.

#### Scenario: Caller on the page
- **GIVEN** the caller's row is on page 1 of 2
- **WHEN** the view shows page 1
- **THEN** the caller's row is marked and the view says it shows page 1 of 2

#### Scenario: Caller off the page
- **GIVEN** the caller is at position 40
- **WHEN** the view shows page 1
- **THEN** no row in the table is marked, and the summary still shows position 40
