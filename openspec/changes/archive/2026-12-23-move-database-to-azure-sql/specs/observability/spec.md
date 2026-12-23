## ADDED Requirements

### Requirement: Start does not wait for the database
Neither application SHALL wait for its database before it answers requests. Each SHALL check the database after
it has started, retrying for a limited time, and SHALL log the database as unreachable only when no attempt
succeeded within that time.

#### Scenario: Slow first connection
- **GIVEN** the website's database accepts its first connection only after a while
- **WHEN** the website starts and a visitor opens the home page
- **THEN** the home page is shown without waiting for the database, the website logs that the database is
  reachable once a connection succeeds, and it logs no unreachable database

#### Scenario: Database stays unreachable
- **WHEN** an application starts and no connection to its database succeeds within the time limit
- **THEN** it logs an Error saying the database is unreachable, and keeps answering requests

## MODIFIED Requirements

### Requirement: What a trace shows
Traces SHALL contain spans for incoming HTTP requests, Blazor circuit start, navigation and event handling,
outgoing HTTP calls, database queries, and MCP requests with their method and, for a tool call, the tool
name. Work done while handling a request or a Blazor event SHALL appear as child spans of that request or
event.

#### Scenario: Click that calls OpenRouter
- **WHEN** a user in the Development environment clicks a button that generates flashcards
- **THEN** one trace contains the span of that event handling and, as its child, the span of the outgoing
  call to OpenRouter with its destination host and duration

#### Scenario: Page that reads the database
- **WHEN** a page of the website handled in the Development environment queries the database
- **THEN** the trace of that request or event contains a span for each query, as children of it

#### Scenario: MCP tool call
- **WHEN** an MCP client calls the tool `get_leaderboard` on the MCP server in the Development environment
- **THEN** the trace contains a span for the MCP request with the method `tools/call` and the tool name
  `get_leaderboard`
