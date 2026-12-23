---
title: Flashcards in AI assistants (MCP tool get_user_flashcards)
type: feature
summary: How a signed-in user sees their own flashcards in an AI assistant through the MCP tool get_user_flashcards without typing their email, how an administrator reads any user's flashcards by email, why a foreign email looks like an unknown one, what the result contains (all states and sources, newest first, at most 1000), the text form, and the flip-card view shown by hosts with MCP Apps.
tags: [mcp, mcp-tool, get_user_flashcards, my-flashcards, show-my-flashcards, flashcards, admin, administrator, role, email, privacy, audit, ai, assistant, claude, vs-code, mcp-apps, view, flip-cards, structured-content, logging]
sources:
  - openspec/specs/mcp-flashcards-tool/spec.md
  - Fiszki.McpServer/Tools/FiszkiTools.cs
  - Fiszki.McpServer/Tools/ToolResults.cs
  - Fiszki.McpServer/Tools/FiszkiResources.cs
  - Fiszki.McpServer/ui/flashcards.html
  - Fiszki.Services/Services/UserFlashcardsService.cs
  - Fiszki.Services/Interfaces/IUserFlashcardsService.cs
  - Fiszki.Services/Models/UserFlashcardsDto.cs
  - Fiszki.Services/DependencyInjection.cs
  - Fiszki.Tests/Services/UserFlashcardsServiceTests.cs
  - Fiszki.McpServer.Tests/FlashcardsToolTests.cs
  - Fiszki.McpServer.Tests/StructuredContentTests.cs
  - Fiszki.McpServer.Tests/ViewTests.cs
  - README.md
verified_commit: 093e88ab30eeef6948c48d9d461eac98b16e2019
confidence: high
---

# Flashcards in AI assistants (MCP tool get_user_flashcards)

## Summary

A Fiszki user who has connected an AI assistant (see [[mcp-server]]) can ask "show my flashcards".
The tool `get_user_flashcards` returns all of the caller's flashcards, active and learned, AI and
manual. The caller is known from the sign-in, so no email is needed. An administrator can also read
another user's flashcards by giving that user's email. Hosts with MCP Apps show the flashcards as flip
cards; other hosts show a text form.

## Business rules

For analysts. Each rule cites the OpenSpec requirement in `openspec/specs/mcp-flashcards-tool/spec.md`
and the code or tests behind it.

1. **Email is optional; without it, the caller's own flashcards.** The only input is `email`. Without
   an email, or with an empty or blank one, the tool returns the caller's own flashcards, the caller
   being the user of the access token (`openspec/specs/mcp-flashcards-tool/spec.md`, requirement
   "Optional email as the only input"; `Fiszki.Tests/Services/UserFlashcardsServiceTests.cs`
   `NoEmail_ReturnsTheCallersOwnFlashcards_WithoutAnAuditEntry`;
   `Fiszki.McpServer.Tests/FlashcardsToolTests.cs` `NoEmail_ReturnsTheCallersOwnFlashcards`,
   `EmptyEmail_ReturnsTheCallersOwnFlashcards`). The tool description tells the assistant to leave the
   email out for the caller's own flashcards and never to ask for it.
2. **An email is matched ignoring letter case,** as on the Login page
   (`Fiszki.Tests/Services/UserFlashcardsServiceTests.cs` `LetterCaseIsIgnored`).
3. **Users read their own flashcards.** With no email or the caller's own email the result is the
   caller's flashcards; with none, an empty list, not an error (requirement "Users read their own
   flashcards"; `Fiszki.Tests/Services/UserFlashcardsServiceTests.cs` `OwnEmail_WithoutFlashcards_IsAnEmptyListNotAnError`).
4. **Administrators read anyone's flashcards.** A caller with the role `Admin` gets the flashcards of
   any existing user, active or inactive. The role is read from the database on every call, so a
   removed role applies to the next call (requirement "Administrators read anyone's flashcards";
   `Fiszki.Tests/Services/UserFlashcardsServiceTests.cs`
   `Administrator_ReadsAnotherUser_EvenAnInactiveOne_AndIsAudited`,
   `AdministratorWhoseRoleWasRemoved_LosesAccessOnTheNextCall`). This is the only place where the role
   changes what a user may do, see [[user-entity]] and [[flashcard-ownership]].
5. **Other users' flashcards stay private.** For anyone who is not an administrator, another user's
   email gives the tool error "No user with this email was found.", exactly as an email without an
   account, so the tool never reveals whether an account exists (requirement "Other users' flashcards
   stay private"; `Fiszki.Tests/Services/UserFlashcardsServiceTests.cs`
   `BasicUser_ForeignEmail_GetsTheSameErrorAsAnUnknownEmail`).
6. **What is returned.** All flashcards of the user, active and archived, AI-generated and manual,
   newest created first; each with question, answer, source, tags, creation date and archiving date or
   none; plus the email and the counts of all, active and archived flashcards (requirement "Which
   flashcards and what they contain"; `Fiszki.Tests/Services/UserFlashcardsServiceTests.cs`
   `MixedFlashcards_AllStatesAndSources_NewestFirst_WithCounts`).
7. **At most 1000.** When the user has more, the result holds the 1000 newest and says how many there
   are in total (requirement "Size limit"; `Fiszki.Tests/Services/UserFlashcardsServiceTests.cs`
   `MoreThan1000Flashcards_ReturnsTheNewest1000_AndSaysHowManyThereAre`).
8. **Text form.** Hosts without MCP Apps get the email, the counts and each flashcard as question and
   answer with source and state. The questions and answers are quoted as data, so flashcard content
   cannot read like instructions to the assistant (requirement "Text form for hosts without MCP Apps";
   `Fiszki.McpServer.Tests/FlashcardsToolTests.cs` `TextForm_KeepsEveryFlashcardInsideItsQuotes_WhateverItContains`).
9. **The flip-card view.** In a host with MCP Apps the flashcards are a grid of cards with the counts
   above; a click flips a card between question and answer; each card shows its source and, if archived,
   a "Learned" marker; an All / Active / Learned filter works without calling the tool again; content is
   shown as plain text (requirements "Flashcard view in MCP Apps hosts", "Filter in the view" and
   "Flashcard content is shown as text"). How hosts render it is checked by hand, not by tests.
10. **Access.** The tool needs the scope `flashcards:read` and a token of an active user; see
    [[mcp-server]].

## User flow

1. The user connects the assistant to the Fiszki MCP server and signs in once (see [[mcp-server]]).
2. The user asks "show my flashcards". The assistant calls `get_user_flashcards` without an email.
3. A host with MCP Apps shows the flip-card view; any host can read the text form.
4. An administrator may ask for another user's flashcards by email; for anyone else that answers
   "No user with this email was found."

## Implementation

For developers.

- **Tool:** `Fiszki.McpServer/Tools/FiszkiTools.cs` `GetUserFlashcards` (optional `email`) calls
  `Fiszki.Services/Services/UserFlashcardsService.cs` `GetByEmailAsync` with the caller's id and maps
  the result into `Fiszki.McpServer/Tools/ToolResults.cs` `UserFlashcardsToolResult` (flashcards as
  `FlashcardEntry`, source `ai` or `manual`, plus `truncated` and `returned`). A not-found result becomes
  the tool error `Fiszki.Services/Services/UserFlashcardsService.cs` `NotFoundMessage`.
- **Access rule (service):** `Fiszki.Services/Services/UserFlashcardsService.cs` `GetByEmailAsync` loads
  the caller's id, email and role; no or a blank email means the caller; otherwise it finds the target by
  lower-cased email; a missing target, or another user while the caller is not `Admin`, throws
  `DomainNotFoundException`. An administrator's read of another user writes an information log entry
  with both user ids and no flashcard content, for auditing. The cap is
  `Fiszki.Services/Services/UserFlashcardsService.cs` `MaxFlashcards` (1000). The service is registered
  in `Fiszki.Services/DependencyInjection.cs` `AddFiszkiServices`; only the MCP server calls it. It is a
  separate service so the website's list (`IFlashcardService`, see [[flashcard-list-and-filters]]) keeps
  its own order and limit.
- **Text form:** `Fiszki.McpServer/Tools/FiszkiTools.cs` `FlashcardsText` (each question and answer as a
  JSON string literal).
- **Structured content:** null properties are kept, so an active flashcard has `archivedAt: null`
  (`Fiszki.McpServer/Tools/ToolResults.cs` `StructuredOptions`;
  `Fiszki.McpServer.Tests/StructuredContentTests.cs`
  `Flashcards_SendNullAsTheArchivingDateOfActiveCards_AndMatchTheOutputSchema`).
- **View:** `Fiszki.McpServer/ui/flashcards.html`, served as `ui://fiszki/flashcards.html`
  (`Fiszki.McpServer/Tools/FiszkiResources.cs` `FlashcardsView`). Tests:
  `Fiszki.McpServer.Tests/ViewTests.cs` `EachTool_PointsAtItsOwnView`.
- **Making an administrator:** there is no screen; `README.md` (section "Administrators") gives the SQL
  that sets a user's role to `Admin`.

## Dependencies and side effects

- Reads only; changes nothing. Writes an audit log entry when an administrator reads another user.
- Exception to [[flashcard-ownership]]: administrators can read, not change, other users' flashcards,
  and only through this tool.
- **Logs.** A successful call is logged as `McpToolCalled` (tool, account id, client id, duration); a refused lookup as `UserFlashcardsLookupRefused` with the reason (`UnknownAccount` or `NotAllowed`) and the masked address, so the logs tell the two apart while the answer does not; an administrator's read of another user as `AdministratorReadUserFlashcards` with both account ids (`Fiszki.Services/Services/UserFlashcardsService.cs` `GetByEmailAsync`). See [[application-logging]].

## Related

- [[mcp-server]]
- [[mcp-leaderboard-tool]]
- [[flashcard-ownership]]
- [[user-entity]]
- [[flashcard-list-and-filters]]
- [[flashcard-archiving]]
