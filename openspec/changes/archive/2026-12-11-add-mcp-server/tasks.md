# Tasks

Start after change `add-oauth-authorization-server` has its token endpoint working (its task group 6);
groups 1 and 2 below do not need it and can start earlier.

## 1. Project setup and spike

- [x] 1.1 Install the template (`dotnet new install Microsoft.McpServer.ProjectTemplates`), run `dotnet new mcpserver -n Fiszki.McpServer --transport remote --self-contained false` in the repository root (framework-dependent like the web app; the template's default is a self-contained single-file executable), add the project to `Fiszki.sln`, remove the sample tool, pin `ModelContextProtocol.AspNetCore` and `ModelContextProtocol.Extensions.Apps` to 2.4.0, reference `Fiszki.Services` and `Fiszki.Database`, map the endpoint at `/mcp` (design D1), and add `Fiszki.McpServer/**` and `Fiszki.McpServer.Tests/**` to `DefaultItemExcludes` in the root `Fiszki.csproj` so the web app does not compile or copy their files; verify `dotnet build Fiszki.sln` succeeds and the MCP Inspector connects to `/mcp` locally and lists no tools
- [x] 1.2 Spike the SDK 2.4.0 details: the MCP authentication scheme and the protected resource metadata, whether a built-in authorization filter can answer HTTP 403 with `insufficient_scope`, and the MCP Apps handshake from the MCP Apps specification (the live check in VS Code and Claude Desktop is part of task 7.3); verify by recording the findings in design.md D3, D5 and D8
- [x] 1.3 Change the CI publish step to publish `Fiszki.csproj` and `Fiszki.McpServer/Fiszki.McpServer.csproj` into separate folders and artifacts (design D10); verify a workflow run produces both artifacts and that the web app's folder holds the same files as the previous solution-wide publish

## 2. Data access and the access rule

- [x] 2.1 Register `FiszkiDbContext` (PostgreSQL, or the in-memory provider in the Test environment) and `AddFiszkiServices` in the MCP server's `Program.cs`; verify the server starts against a local PostgreSQL
- [x] 2.2 Implement `IUserFlashcardsService.GetByEmailAsync` as in design D6 (empty email, role read per call, letter case ignored, foreign email for non-admins same as unknown, all states, newest first, counts, 1000 cap, admin audit log entry) and register it in `AddFiszkiServices`; verify unit tests in `Fiszki.Tests` for every case listed in design D9

## 3. Authentication and scopes

- [x] 3.1 Configure JWT bearer validation, the SDK's MCP challenge scheme, the protected resource metadata and `RequireAuthorization` on `/mcp` with the `OAuth:Issuer` and `Mcp:ResourceUrl` options (design D3); create `Fiszki.McpServer.Tests` with `WebApplicationFactory`, the in-memory database and a test signing key; verify integration tests for no token, an expired token, another issuer, another audience and the metadata document
- [x] 3.2 Resolve the caller in `OnTokenValidated` and refuse missing or inactive users (design D4); verify integration tests that both get 401 and no tool runs
- [x] 3.3 Add the scope check before the MCP endpoint, as middleware or the SDK filter chosen in the spike (design D5); verify integration tests that a token with only `leaderboard:read` gets 403 with `insufficient_scope` and `flashcards:read` for `get_user_flashcards`, and that `tools/list` returns both tools marked read-only
- [x] 3.4 Turn unexpected tool failures into the generic tool error; verify an integration test with a failing data source shows "The request could not be completed. Please try again later." and no technical details
- [x] 3.5 Run `Fiszki.McpServer.Tests` in the CI unit-test job; verify a workflow run executes and reports it

## 4. Leaderboard tool

- [x] 4.1 Implement `get_leaderboard` (optional `page`, read-only, text form and structured content with an output schema) on top of `ILeaderboardService.GetAsync` (design D7); verify integration tests for the default page, a page past the end, the caller's row marked, the caller off the page with position and gap, only masked emails, numbers equal to the service result, and the text form

## 5. Flashcards tool

- [x] 5.1 Implement `get_user_flashcards` (only `email`, read-only, both error messages, text form and structured content with the `truncated` flag and total count) on top of `IUserFlashcardsService`; verify integration tests for own email, letter case, empty email, an administrator reading another user, a basic user's foreign email giving the same error as an unknown email, mixed flashcards with order and counts, and more than 1000 flashcards

## 6. Flashcard view

- [x] 6.1 Write `ui/flashcards.html` as in design D8 (handshake, card grid with counts, flip, source and archived markers, All / Active / Archived filter, `textContent` only, light and dark theme), embed it, register it as `ui://fiszki/flashcards.html` with `McpApps.HtmlMimeType`, link it with `[McpAppUi]` and call `WithMcpApps()`; verify integration tests that the tool's metadata names the resource, the resource is served with the Apps MIME type, and the HTML contains no `http://` or `https://` reference

## 7. Documentation, deployment and host checks

- [x] 7.1 Add `OAuth:Issuer` and `Mcp:ResourceUrl` placeholders without secrets to the MCP server's `appsettings.json`, and add a README section: what the server offers, its configuration, how to connect from Claude (custom connector) and VS Code (`mcp.json`), and how to give a user the `Admin` role in the database; verify by following the README's local steps (migrations, web app on 5290, MCP server on 5300) and running a scripted host against them: discovery from the 401, sign-in, consent and code exchange with PKCE and `resource`, both tools, `403 insufficient_scope` for a token without `flashcards:read`, and another user's flashcards after the README's `Admin` SQL (connecting real hosts such as VS Code is task 7.3)
- [ ] 7.2 Add the conditional deploy for the MCP Web App `fiszki-mcp` (design D10): a `changes` job that sets `mcp=true` when the push changes `Fiszki.McpServer/**`, `Fiszki.Services/**`, `Fiszki.Database/**` or the workflow file (everything counts as changed without a usable `before` commit), a deploy job with the `AZURE_MCP_WEBAPP_PUBLISH_PROFILE` secret that runs on a push to `main` after `required-status-check` when `mcp=true`, and a `deploy_mcp` input for a manual run on `main`; the web app's deploy stays unconditional; verify on a branch that the workflow parses and the `changes` job reports `mcp=true` for a change under `Fiszki.Services/` and `mcp=false` for a change only under `Components/`, and after the first merge that `fiszki-mcp` was deployed
- [ ] 7.3 Check by hand in VS Code and Claude Desktop against a locally running web app and MCP server, after task group 8: both views' handshake with each host (each renders and gets the tool result), sign-in and consent, both tools, asking "show my flashcards" without giving an email, flipping, markers and filter in the flashcard view, the summary with the gap, the marked row and the page in the leaderboard view, a tool error's message shown in the view, a flashcard `<script>alert(1)</script>` shown literally, and a host without MCP Apps (Claude Code) getting the text form of both tools; verify by recording the results with screenshots in the pull request description

## 8. Structured content and a view for every tool

Found after the first deploy; do this group before 7.3. Task 8.4 came from trying "show my flashcards".

- [x] 8.1 Serialize structured content in `ToolResults.Success` with a copy of `McpJsonUtilities.DefaultOptions` whose `DefaultIgnoreCondition` is `Never` (design D7); add a test helper that checks a `structuredContent` against the tool's `outputSchema` from `tools/list` (required properties and types, recursively); verify integration tests that `get_leaderboard` called by the leader has `rivalMaskedEmail` and `pointsGap` as `null` and passes the check, and that `get_user_flashcards` with active and archived flashcards has `archivedAt` as `null` on every active one and passes the check; after the next deploy, verify Claude Code shows `get_user_flashcards` for an account with active flashcards
- [x] 8.2 Write `ui/leaderboard.html` as in design D11 (summary card with the gap or "You lead the ranking", table with the caller's row and the first three positions marked, "Page X of Y", `textContent` only, light and dark theme, the text block for a tool error), embed it, register it as `ui://fiszki/leaderboard.html` with `McpApps.HtmlMimeType` and link it with `[McpAppUi]` on `get_leaderboard`; verify integration tests that the tool's metadata names the resource, the resource is served with the Apps MIME type, and the HTML contains no `http://` or `https://` reference
- [x] 8.3 Add an integration test that every tool in `tools/list` names a `ui://fiszki/` resource the server serves with the Apps MIME type (spec `mcp-server`, "Every tool has a view"), and mention both views in the README section on the MCP server; verify the test fails when `[McpAppUi]` is removed from one tool and passes with both
- [x] 8.4 Make `email` optional in `get_user_flashcards` and `IUserFlashcardsService.GetByEmailAsync` (design D6, spec mcp-flashcards-tool "Optional email as the only input"): no email or an empty one returns the caller's own flashcards with the caller's email; remove "An email is required."; the tool description tells the model to leave `email` out for the caller's own flashcards; update the README's tool table; verify unit tests for no email and a blank email, unchanged tests for own, foreign and admin reads, and integration tests that `tools/list` no longer lists `email` as required and that a call without arguments returns the caller's flashcards

## Workflow follow-up

- `fiszki-mcp` exists since 2026-12-03 (Linux, Free plan `ASP-Fiszkigroup-a1f6`, `https://fiszki-mcp.azurewebsites.net`, created with the Azure CLI; HTTPS only, SCM basic auth, `ASPNETCORE_FORWARDEDHEADERS_ENABLED`, `OAuth__Issuer`, `Mcp__ResourceUrl` set). `ConnectionStrings__FiszkiDatabase` and the repository secret `AZURE_MCP_WEBAPP_PUBLISH_PROFILE` were set too (checked 2026-12-11), so nothing in Azure or GitHub blocks the merge.
- After the first deploy, run the MCP Inspector against `https://fiszki-mcp.azurewebsites.net/mcp`.
- Archive the change after review; the archive ends with `wiki-ingest` as configured in `openspec/config.yaml`.
