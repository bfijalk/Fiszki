---
title: Leaderboard in AI assistants (MCP tool get_leaderboard)
type: feature
summary: How a signed-in user sees the leaderboard and their own place in an AI assistant through the MCP tool get_leaderboard: same ranking and masking as the Leaderboard page, an optional page number, the caller's position and gap to the user above, a text form, schema-checked structured content, and the leaderboard view shown by hosts with MCP Apps.
tags: [mcp, mcp-tool, get_leaderboard, leaderboard, ranking, points, position, rival, gap, masked-email, ai, assistant, claude, vs-code, mcp-apps, view, structured-content, logging]
sources:
  - openspec/specs/mcp-leaderboard-tool/spec.md
  - Fiszki.McpServer/Tools/FiszkiTools.cs
  - Fiszki.McpServer/Tools/ToolResults.cs
  - Fiszki.McpServer/Tools/FiszkiResources.cs
  - Fiszki.McpServer/ui/leaderboard.html
  - Fiszki.Services/Services/LeaderboardService.cs
  - Fiszki.McpServer.Tests/LeaderboardToolTests.cs
  - Fiszki.McpServer.Tests/StructuredContentTests.cs
  - Fiszki.McpServer.Tests/ViewTests.cs
verified_commit: 093e88ab30eeef6948c48d9d461eac98b16e2019
confidence: high
---

# Leaderboard in AI assistants (MCP tool get_leaderboard)

## Summary

A Fiszki user who has connected an AI assistant (an MCP host such as Claude or VS Code, see
[[mcp-server]]) can ask it for the leaderboard. The tool `get_leaderboard` returns one page of the
ranking, exactly as the [[leaderboard]] page computes it, plus the caller's own place and the gap to
the user directly above. Hosts with MCP Apps show it as a designed view; other hosts show a text form.

## Business rules

For analysts. Each rule cites the OpenSpec requirement in `openspec/specs/mcp-leaderboard-tool/spec.md`
and the code or tests behind it.

1. **Same ranking as the Leaderboard page.** Positions, points (1 per flashcard plus 3 per archived
   flashcard), flashcards, archived flashcards, learning progress and the tie-break are those of the
   leaderboard capability, because the tool calls the same service (`openspec/specs/mcp-leaderboard-tool/spec.md`,
   requirement "Same ranking as the leaderboard page"; `Fiszki.McpServer.Tests/LeaderboardToolTests.cs`
   `DefaultPage_IsPage1_WithUniqueConsecutivePositions_AndTheSameNumbersAsTheService`). The rules
   themselves are on [[leaderboard]].
2. **Optional page, 30 users per page.** Without a page the tool returns page 1; a page outside the
   range is moved to the nearest valid page (requirement "Page input";
   `Fiszki.McpServer.Tests/LeaderboardToolTests.cs` `PagePastTheEnd_IsMovedToTheLastPage`).
3. **The caller's place is always there.** The result gives the caller's position, points, flashcards,
   learned flashcards and learning progress, and either that the caller leads, or the masked email of the
   user directly above with the gap in points, or that this user has the same points and reached them
   first, even when the caller is not on the returned page (requirement "Result content";
   `Fiszki.McpServer.Tests/LeaderboardToolTests.cs` `CallerOffThePage_StillGetsTheirPositionAndTheGapToTheUserAbove`).
4. **Only masked emails.** Every user, the caller included, appears only by the masked email the
   Leaderboard page uses; the caller's row is marked (requirement "Only masked emails";
   `Fiszki.McpServer.Tests/LeaderboardToolTests.cs` `CallersRow_IsMarked_AndShowsOnlyTheMaskedEmail`).
5. **A readable text form.** The text names the caller's position and points and lists each row with
   position, masked email and points (requirement "Readable text form";
   `Fiszki.McpServer.Tests/LeaderboardToolTests.cs` `TextForm_NamesTheCallersPlaceAndListsTheRows`).
6. **The leaderboard view.** In a host with MCP Apps the result is shown as a summary of the caller's
   place above a table of the page; the caller's row is marked and the view says which page of how
   many it shows (requirements "Leaderboard view in MCP Apps hosts", "Caller summary in the leaderboard
   view" and "Table in the leaderboard view"). How hosts render it is checked by hand, not by tests.
7. **Access.** The tool needs the scope `leaderboard:read` and a token of an active user; see
   [[mcp-server]].

## User flow

1. The user connects the assistant to the Fiszki MCP server (its address is in `README.md`, section
   "MCP Server") and signs in to Fiszki once (see [[mcp-server]] and [[oauth-authorization]]).
2. The user asks, for example, "show me the leaderboard" or "where am I in the ranking?".
3. The assistant calls `get_leaderboard`, optionally with a page number.
4. A host with MCP Apps shows the leaderboard view; any host can read the text form.
5. To see another page the user asks again; the view itself does not switch pages.

## Implementation

For developers.

- **Tool:** `Fiszki.McpServer/Tools/FiszkiTools.cs` `GetLeaderboard` calls
  `Fiszki.Services/Services/LeaderboardService.cs` `GetAsync` with the caller's id and the page, then maps
  the page and its banner field by field into `Fiszki.McpServer/Tools/ToolResults.cs`
  `LeaderboardToolResult` (rows as `LeaderboardEntry`, the caller as `LeaderboardCaller`).
- **Text form:** `Fiszki.McpServer/Tools/FiszkiTools.cs` `LeaderboardText`.
- **Structured content:** serialized with null properties kept, so the leader's `rivalMaskedEmail` and
  `pointsGap` are sent as `null` and the content validates against the output schema
  (`Fiszki.McpServer/Tools/ToolResults.cs` `StructuredOptions`;
  `Fiszki.McpServer.Tests/StructuredContentTests.cs`
  `Leaderboard_ForTheLeader_SendsNullForTheUserAbove_AndMatchesTheOutputSchema`).
- **View:** `Fiszki.McpServer/ui/leaderboard.html`, served as `ui://fiszki/leaderboard.html`
  (`Fiszki.McpServer/Tools/FiszkiResources.cs` `LeaderboardView`). A summary card (position, points,
  flashcards, learned, a progress bar, the gap or "You lead the ranking"), then a table with the caller's
  row highlighted, the first three positions marked and "Page X of Y"; when the caller is not on the page
  it adds which page they are on. Narrow hosts hide the Flashcards and Learned columns and the progress
  bars in the table. A tool error shows its message (`Fiszki.McpServer/ui/leaderboard.html` `showText`).
  Tests: `Fiszki.McpServer.Tests/ViewTests.cs` `EachTool_PointsAtItsOwnView`.

## Dependencies and side effects

- Reads only; changes nothing. Uses the ranking of [[leaderboard]] and the access checks of
  [[mcp-server]].
- **Logs.** A successful call is logged as `McpToolCalled` with the tool, the account id, the client id and the duration; a failure as `McpToolFailed` (`Fiszki.McpServer/Tools/FiszkiTools.cs` `GetLeaderboard`). See [[application-logging]].

## Related

- [[leaderboard]]
- [[mcp-server]]
- [[mcp-flashcards-tool]]
