# Proposal

## Why

Users want to check their ranking and look through their flashcards from an AI assistant such as
Claude or VS Code, without opening the web app. An administrator also needs to look up the flashcards
of one specific user. The Model Context Protocol (MCP) is the standard way to give AI hosts such tools,
and its MCP Apps extension lets a host show the flashcards as cards instead of plain text. Change
`add-oauth-authorization-server` gives the server a way to know who is calling, so this change builds
on it.

## What Changes

- A new .NET project, `Fiszki.McpServer`, created from the official `mcpserver` template with the HTTP
  transport. It is added to `Fiszki.sln` and reads the same PostgreSQL database through
  `Fiszki.Services` and `Fiszki.Database`.
- The server is an OAuth protected resource. A call without a valid access token from Fiszki gets
  `401` and the address of the server's protected resource metadata, which names Fiszki as the
  authorization server. Tokens are checked for issuer, signature, audience, lifetime and scope. The
  token's user must be an active Fiszki user.
- Tool `get_leaderboard`: one page of the leaderboard, ranked and masked exactly as on the leaderboard
  page, plus the caller's own position. It requires the `leaderboard:read` scope.
- Tool `get_user_flashcards`: its only input, optional, is a user's email; without it the tool reads the
  signed-in caller's own flashcards, so "show my flashcards" needs no email. It returns all flashcards of
  that user, active and archived, AI-generated and manual. It requires the `flashcards:read` scope. A
  user can read their own flashcards. An administrator (role `Admin`) can read anyone's. For anyone else a foreign
  email behaves exactly like an unknown one.
- An MCP App view for every tool, so hosts that support MCP Apps show each result in the chat as a
  designed view. `get_user_flashcards` shows the flashcards as cards that flip between question and
  answer, with source and archived markers. `get_leaderboard` shows the caller's place as a summary card
  above a table of the page, with the caller's row highlighted. Hosts without MCP Apps get a text
  summary.
- This is the first feature that uses the `Admin` role. The web app does not change; giving a user the
  role stays a manual database change.
- The server is deployed as its own Azure Web App by the existing GitHub Actions workflow.

Not changing: no tool creates, changes or deletes data; no other tools; the web app's pages stay as
they are.

## Capabilities

### New Capabilities
- `mcp-server`: the MCP endpoint, its authentication as an OAuth protected resource, how a token maps to
  an active Fiszki user, scope checks, and the rules shared by all tools: error behavior, structured
  content that matches its output schema, and a view for every tool.
- `mcp-leaderboard-tool`: the `get_leaderboard` tool, its input, output and access, and the MCP App view
  that shows the ranking.
- `mcp-flashcards-tool`: the `get_user_flashcards` tool, who may read whose flashcards, its output, and
  the MCP App view that shows the flashcards.

### Modified Capabilities

None. The leaderboard rules (`leaderboard`) are reused as they are.

## Impact

- **New projects:** `Fiszki.McpServer` (ASP.NET Core, `ModelContextProtocol.AspNetCore` and
  `ModelContextProtocol.Extensions.Apps` 2.4.0, JWT bearer validation) and `Fiszki.McpServer.Tests`
  (integration tests). Both are added to `Fiszki.sln`.
- **Services:** `IUserService` gets a lookup by email that returns the user's id and role.
  `IFlashcardService` gets a list of all of a user's flashcards regardless of state, capped.
  Existing methods do not change.
- **Configuration:** the MCP server's public address, the Fiszki issuer address, and the database
  connection string. The web app's `OAuth:Resources` must contain the MCP server's address.
- **Deployment:** a second Azure Web App and a new deploy job with its own publish profile secret. The
  Azure resource itself is created by hand.
- **Dependency:** change `add-oauth-authorization-server` must be deployed first.
- **Wiki:** new pages for the MCP server after this change is archived, and updates to the pages on
  architecture, roles and flashcard ownership, which today say that roles do nothing and that the
  leaderboard is the only place with other users' data.
