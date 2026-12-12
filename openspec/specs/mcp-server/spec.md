# mcp-server Specification

## Purpose

Gives MCP hosts such as Claude and VS Code read-only access to Fiszki data on behalf of a signed-in
Fiszki user, as an OAuth protected resource that accepts only tokens Fiszki issued for it.

## Requirements

### Requirement: MCP endpoint and tool list
The system SHALL serve one MCP endpoint at `/mcp` over the Streamable HTTP transport. Outside local
development it SHALL be reachable only over HTTPS. The tool list SHALL contain exactly `get_leaderboard`
and `get_user_flashcards`, both marked as read-only.

#### Scenario: Listing tools
- **WHEN** a client with a valid access token asks for the tool list
- **THEN** it gets exactly `get_leaderboard` and `get_user_flashcards`, each marked read-only

### Requirement: Protected resource metadata
The system SHALL publish OAuth protected resource metadata at `/.well-known/oauth-protected-resource/mcp`,
the RFC 9728 address for the resource `/mcp`.
It SHALL name the MCP endpoint's address as the resource, the Fiszki web app as the only authorization
server, and the scopes `leaderboard:read` and `flashcards:read`.

#### Scenario: A host discovers where to sign in
- **WHEN** a client requests the protected resource metadata
- **THEN** the response names the `/mcp` address as the resource, the Fiszki web app as the authorization server, and both scopes

### Requirement: Requests without a valid token
The system SHALL answer a request with no access token, or with a token that is expired, has a bad
signature or comes from another issuer, with HTTP 401 and a `WWW-Authenticate` header that points to the
protected resource metadata. It SHALL run no tool for such a request.

#### Scenario: No token
- **WHEN** a client calls `/mcp` without an access token
- **THEN** the response is 401 with a `WWW-Authenticate` header containing the `resource_metadata` address

#### Scenario: Expired token
- **WHEN** a client calls a tool with an access token that expired
- **THEN** the response is 401 and the tool does not run

#### Scenario: Token from another issuer
- **WHEN** a client calls a tool with a token signed by an issuer other than Fiszki
- **THEN** the response is 401 and the tool does not run

### Requirement: Token audience
The system SHALL accept only access tokens whose audience is its own `/mcp` address.

#### Scenario: Token for another resource
- **WHEN** a client calls a tool with a Fiszki token issued for a different resource
- **THEN** the response is 401 and the tool does not run

### Requirement: Token user must be an active user
The system SHALL treat the token's subject as a Fiszki user id. It SHALL refuse the request with HTTP 401
when no user has that id or the user is inactive.

#### Scenario: Inactive user
- **GIVEN** a valid token for a user whose account is inactive
- **WHEN** the client calls a tool
- **THEN** the response is 401 and the tool does not run

### Requirement: Scope check per tool
The system SHALL run a tool only when the token carries the tool's scope: `leaderboard:read` for
`get_leaderboard` and `flashcards:read` for `get_user_flashcards`. A call without the scope SHALL be
answered with HTTP 403 and a `WWW-Authenticate` header with the error `insufficient_scope` naming the
missing scope.

#### Scenario: Missing scope
- **GIVEN** a token that carries only `leaderboard:read`
- **WHEN** the client calls `get_user_flashcards`
- **THEN** the response is 403 with `insufficient_scope` and the scope `flashcards:read`, and the tool does not run

### Requirement: Read-only access
No tool SHALL create, change or delete any data in Fiszki.

#### Scenario: Data unchanged
- **WHEN** a client calls every tool with any input
- **THEN** no flashcard, user or other record in Fiszki is created, changed or deleted

### Requirement: Tokens stay with the server
The system SHALL NOT forward a client's access token to any other service. It SHALL read the data it
returns from the Fiszki database itself.

#### Scenario: Handling a call
- **WHEN** the server handles a tool call
- **THEN** it sends the client's access token to no other service

### Requirement: Errors reveal no internals
When a tool fails for an unexpected reason, the system SHALL return a tool error with the message "The
request could not be completed. Please try again later." and SHALL NOT include exception details, stack
traces or database messages.

#### Scenario: Database unavailable
- **GIVEN** the database cannot be reached
- **WHEN** a client calls `get_leaderboard`
- **THEN** the result is a tool error with the generic message and no technical details

### Requirement: Structured content matches the output schema
Every tool SHALL declare an output schema, and the structured content of its successful result SHALL
validate against that schema. A property without a value SHALL be sent as `null`, not left out.

#### Scenario: Leader of the ranking
- **GIVEN** the caller is at position 1
- **WHEN** the caller calls `get_leaderboard`
- **THEN** the structured content has `rivalMaskedEmail` and `pointsGap` set to `null` and validates against the tool's output schema

#### Scenario: Active flashcards
- **GIVEN** the user has active and archived flashcards
- **WHEN** the user calls `get_user_flashcards` with their own email
- **THEN** every active flashcard in the structured content has `archivedAt` set to `null`, and the content validates against the tool's output schema

### Requirement: Every tool has a view
Every tool SHALL be linked to an MCP App view, so that a host that supports MCP Apps shows the tool's
result in the chat as a designed view instead of plain text. Every tool SHALL still return its complete
text form for hosts without MCP Apps.

#### Scenario: Tool list
- **WHEN** a client with a valid access token asks for the tool list
- **THEN** every tool names a `ui://fiszki/` view resource, and the server serves each such resource with the MCP Apps MIME type

#### Scenario: Host without MCP Apps
- **WHEN** a host that does not support MCP Apps calls any tool
- **THEN** it gets the tool's complete text form

### Requirement: Views are self-contained and show data as text
Every view SHALL load nothing from outside the server's own resource, SHALL show Fiszki data such as
flashcard content and masked emails as plain text and never as HTML or script, and SHALL follow the
host's light or dark theme.

#### Scenario: Markup in Fiszki data
- **GIVEN** a value shown by a view contains `<script>alert(1)</script>`
- **WHEN** the view shows it
- **THEN** the view shows those characters literally and no script runs

#### Scenario: Dark theme
- **GIVEN** the host reports the dark theme
- **WHEN** a view is shown
- **THEN** the view uses dark colors

### Requirement: Tool errors in a view
When a tool returns a tool error, its view SHALL show the error message instead of an empty view.

#### Scenario: Tool error in a view
- **GIVEN** a host that supports MCP Apps
- **WHEN** `get_user_flashcards` returns the tool error "No user with this email was found."
- **THEN** the view shows that message
