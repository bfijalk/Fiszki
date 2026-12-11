# Design

## Context

- **Template.** `Microsoft.McpServer.ProjectTemplates` 1.2.1, short name `mcpserver`, option
  `--transport local|remote`. The `remote` variant is an ASP.NET Core app: `AddMcpServer()`,
  `WithHttpTransport` with `Stateless = true`, a sample `RandomNumberTools`, and `app.MapMcp()`. It
  references `ModelContextProtocol.AspNetCore` 1.2.0.
- **MCP Apps.** `ModelContextProtocol.Extensions.Apps` 2.4.0 depends on `ModelContextProtocol` 2.4.0. It
  provides `WithMcpApps()`, the `[McpAppUi(ResourceUri = ...)]` attribute for tools,
  `McpApps.HtmlMimeType` for the view resource, and tool visibility (model, app). Some of these APIs are
  marked experimental.
- **Services to reuse.** `ILeaderboardService.GetAsync(currentUserId, page)` already returns the page,
  the masked rows and the caller's banner, and clamps the page. `IFlashcardService.ListAsync` filters by
  state and clamps `take` to 500. `IUserService` has no lookup by email. `AddFiszkiServices` registers
  all services, including an OpenRouter HTTP client that is created only when generation is used.
- **Tokens.** From change `add-oauth-authorization-server`: signed, unencrypted JWT access tokens with
  `sub` (user id), `scope`, `aud` (the MCP address) and `client_id`, valid 15 minutes. The issuer is the
  web app, which publishes its metadata and signing keys.
- **CI.** `.github/workflows/ci-cd.yml` publishes the whole `Fiszki.sln` into one `./publish` folder and
  deploys it to the Web App `Fiszki`. Unit tests run only `Fiszki.Tests`.
- **Test mode.** The web app's in-memory test database lives inside its own process, so a second
  process cannot see it.

See proposal.md for the motivation and the specs for the required behavior.

## Goals / Non-Goals

**Goals:**
- One source of truth for the rules: the MCP tools call the same services as the web pages, so the
  ranking, points and masking cannot drift apart.
- The access rule "own flashcards, or any user's for an administrator" lives in the services layer and
  is unit tested like the rest of the business rules.
- A host that does not support MCP Apps still gets a complete, readable answer.
- A host that supports MCP Apps shows every tool's result as a designed view, not as plain text (D11).

**Non-Goals:**
- No HTTP API in the web app for the MCP server to call.
- No write tools, no prompts and no resources other than the tools' views.
- No browser tests of the views inside a real host. Hosts are checked by hand (task group 7).
- No admin screen for roles.

## Decisions

### D1: Create the project from the template, then upgrade the SDK

Run `dotnet new mcpserver -n Fiszki.McpServer --transport remote --self-contained false` in the
repository root and add the project to `Fiszki.sln`. The template's default is a self-contained
single-file executable for six platforms; the MCP server is instead framework-dependent like the web app,
because the App Service's .NET 10 runtime stack runs a regular published app (it runs on its own Linux
plan, see D10). Remove the sample tool. Upgrade `ModelContextProtocol.AspNetCore` to 2.4.0
(pinned) and add `ModelContextProtocol.Extensions.Apps` 2.4.0, because the Apps extension needs the 2.x
core. Keep the template's stateless HTTP transport: the tools make no requests back to the client
(sampling, elicitation), so no session state is needed and the server can restart freely. Map the
endpoint at `/mcp` (`app.MapMcp("/mcp")`), so the root address is free for the metadata.

Pinning the exact version also keeps NuGet from picking `ModelContextProtocol` 1.3.0 from the
organization's internal feed.

### D2: Reference `Fiszki.Services` and `Fiszki.Database` directly

The MCP server registers `FiszkiDbContext` and calls `AddFiszkiServices`, like the web app, and reads
the same PostgreSQL database.

Alternative: call the web app over HTTP. There is no API to call, so one would have to be built, secured
and versioned for no gain. The cost of the chosen way is that both apps share the schema: a migration
must reach the database before either app is deployed. The MCP server only reads, so it never adds
migrations of its own.

### D3: Token validation with JWT bearer and the SDK's MCP challenge

- JWT bearer authentication: `Authority` = `OAuth:Issuer` (metadata and signing keys discovered from
  the web app), `ValidAudience` = `Mcp:ResourceUrl`, issuer checked, lifetime checked with a small clock
  skew, `MapInboundClaims = false` so that `sub` and `scope` keep their names.
- The SDK's MCP authentication scheme (`AddMcp`, `McpAuthenticationDefaults.AuthenticationScheme`) is the
  challenge scheme. It answers 401 with `WWW-Authenticate: Bearer resource_metadata="..."` and serves the
  protected resource metadata (`McpAuthenticationOptions.ResourceMetadata`: resource, authorization
  servers, scopes) at `/.well-known/oauth-protected-resource/mcp`, the RFC 9728 address for the resource
  `/mcp` and the first one Claude probes.
- `MapMcp("/mcp").RequireAuthorization()`.

Spike result (task 1.2, 2026-12-03): `ModelContextProtocol.AspNetCore` 2.4.0 has all of it
(`AddAuthentication().AddMcp(...)`, `McpAuthenticationHandler`, `McpAuthenticationOptions.ResourceMetadata`
and `ResourceMetadataUri`, `McpAuthenticationEvents.OnResourceMetadataRequest`). When `ResourceMetadataUri`
is not set, the handler uses `/.well-known/oauth-protected-resource/<resource path>`, so no own endpoint
is needed. The spec `mcp-server` names that address. The resource in the metadata is set from
`Mcp:ResourceUrl`, not from the request, so it matches the address users enter exactly.

Alternative: OpenIddict validation with token introspection. It would make a disconnect take effect at
once, but every tool call would then wait for a call to the web app, and the server would depend on
OpenIddict. The 15-minute token lifetime is the accepted bound instead.

### D4: Resolve the caller on every request

In the JWT `OnTokenValidated` event, load the user by `sub` (id and active flag only) and fail the
authentication when the user is missing or inactive, which gives 401. Tools read the caller's id from
the `sub` claim. The role is not taken from the token: the access rule reads it from the database on
each call (D6), so a role change applies to the next call.

### D5: Scope check before the tool runs

The scope check happens in HTTP middleware placed before the MCP endpoint, because the spec requires
HTTP 403 with `WWW-Authenticate: Bearer error="insufficient_scope", scope="..."`. A JSON-RPC error inside
an HTTP 200 would not let the host start a step-up authorization. The middleware buffers the request
body, reads the JSON-RPC `method` and, for `tools/call`, the tool name. It compares the tool name with
a fixed map (`get_leaderboard` to `leaderboard:read`, `get_user_flashcards` to `flashcards:read`). All
other methods pass through, so `tools/list` shows both tools to any valid token.

Spike result (task 1.2): `AddAuthorizationFilters()` in SDK 2.4.0 honours `[Authorize]` on tools, but it
answers inside the JSON-RPC response and hides unauthorized tools from `tools/list`; the package has no
`insufficient_scope` or HTTP 403 handling at all. The middleware above is therefore what is built, and
`AddAuthorizationFilters()` is not used (the spec wants both tools listed to any valid token).

### D6: The access rule as a service in `Fiszki.Services`

A new `IUserFlashcardsService.GetByEmailAsync(Guid callerId, string? email, CancellationToken)`:
1. No email, or an empty one, means the caller: the target is the caller, found by id, and no audit log
   entry is written. This is what "show my flashcards" uses, since the caller is already known from the
   token and need not type their email.
2. Load the caller's role from `users`.
3. Otherwise find the target user by email ignoring letter case, as `UserService.LoginAsync` does.
4. If the target is missing, or is not the caller while the caller is not `Admin`, throw
   `DomainNotFoundException`. The tool turns that into "No user with this email was found."
5. Return the target's email, the counts (all, active, archived) and the 1000 newest flashcards by
   creation time, regardless of state, as `FlashcardDto`.

It is a new service and not a change to `IFlashcardService.ListAsync`, so the web page's list, its order
and its 500 clamp stay as they are. An administrator's read of another user's flashcards writes a log
entry with both user ids and no flashcard content, so such reads can be audited.

Alternative: put the rule in the MCP tool. The rule would then sit outside the services layer and its
unit tests, and a later caller could skip it.

Alternative for the caller's own flashcards: a third tool `get_my_flashcards` without inputs. It is
plainer for the model, but adds a tool, a scope mapping (D5) and a view link for the same result. The
optional `email` keeps one tool, and its description tells the model to leave `email` out for the caller's
own flashcards.

### D7: Tool results carry text and structured content

Both tools return a `CallToolResult` with:
- a text block, the readable form the specs require, which every host and model can use;
- `structuredContent`, a JSON object with a declared output schema, which the view and capable clients
  use.

The leaderboard tool maps `LeaderboardPageDto` field by field. The flashcards tool maps the service
result and adds the `truncated` flag and the total count. Hosts differ in which part they show the model,
so each part is complete on its own.

Structured content is serialized with a copy of `McpJsonUtilities.DefaultOptions` whose
`DefaultIgnoreCondition` is `Never`. The SDK's options leave out null properties, while the output schema
generated from the result records lists every property as required (nullable ones with a `null` type),
so a missing property fails a host that checks the schema. Found after the first deploy: Claude Code
rejected `get_user_flashcards` for a user with active flashcards (`archivedAt`) and would reject
`get_leaderboard` for the leader (`rivalMaskedEmail`, `pointsGap`), showing an error instead of the text form.

Alternative: make the nullable record parameters optional (`= null`), so the schema stops requiring them.
Clients and the views would then have to handle a missing property and `null` as two cases, and every new
nullable field would need the same care.

### D8: The flashcard view as one self-contained HTML file

`ui/flashcards.html` is an embedded resource, registered as the MCP resource
`ui://fiszki/flashcards.html` with the MIME type `McpApps.HtmlMimeType`. `get_user_flashcards` carries
`[McpAppUi(ResourceUri = "ui://fiszki/flashcards.html")]`, and the server calls `WithMcpApps()`.

- Inline CSS and plain JavaScript, with no external scripts, fonts or images, so the host's default
  Content Security Policy needs no exceptions.
- The script performs the MCP Apps handshake with the host over `postMessage` (`ui/initialize`, then
  `ui/notifications/initialized`) and renders when `ui/notifications/tool-result` delivers the
  `structuredContent`.
- Spike result (task 1.2), from the MCP Apps specification 2026-01-26 (extension `io.modelcontextprotocol/ui`):
  - Resource MIME type `text/html;profile=mcp-app` (`McpApps.HtmlMimeType`), URI scheme `ui://`; the tool
    links to it through `_meta.ui.resourceUri` (what `[McpAppUi]` writes), visibility defaults to model and app.
  - Messages are JSON-RPC 2.0 over `window.parent.postMessage(message, "*")`; replies match by `id`.
  - The view sends the request `ui/initialize` with `protocolVersion: "2026-01-26"`, its name and version and
    its capabilities. The specification's prose and its example disagree on the field names
    (`appInfo`/`appCapabilities` against `clientInfo`/`capabilities`), so the view sends both. The result
    carries `hostContext` (`theme` is `light` or `dark`, `styles.variables` with CSS custom properties).
    The view then sends the notification `ui/notifications/initialized`; the host sends nothing before it.
  - Data arrives as `ui/notifications/tool-input` (`params.arguments`) and `ui/notifications/tool-result`
    (`params` is the `CallToolResult`: `content`, `structuredContent`). Theme changes arrive as
    `ui/notifications/host-context-changed`. The host may ask `ui/resource-teardown`, answered with `{}`.
  - The view should report its size with `ui/notifications/size-changed` (`width`, `height`) from a
    `ResizeObserver`.
  - Without a declared `csp`, the host applies `default-src 'none'; script-src 'self' 'unsafe-inline';
    style-src 'self' 'unsafe-inline'; img-src 'self' data:; connect-src 'none'`, which an inline,
    self-contained page fits without declaring anything.
  - Not checked yet: how VS Code and Claude Desktop actually render a view. That needs the hosts and is done
    by hand with the real view in task 7.3.
- Content is written with `textContent` only, never `innerHTML`, as the spec on content shown as text
  requires.
- Cards flip with a CSS transform. The All, Active and Archived filter works on the data already
  received. Colors follow the host's theme: `hostContext.theme` and `styles.variables` when the host sends
  them, `prefers-color-scheme` otherwise.

Alternative: the official JavaScript SDK `@modelcontextprotocol/ext-apps`. It handles the protocol for
us, but needs a Node build step in a .NET repository for one small view. If the hand-written handshake
proves brittle during the host checks, bundling the SDK is the fallback.

### D9: Tests

- **Unit tests** in `Fiszki.Tests` for `IUserFlashcardsService`: own email, no email and an empty email
  (both the caller's own), admin and another user, basic user and another user, unknown email, letter case, role changed between calls,
  mixed states and sources, order, the 1000 cap and the counts.
- **Integration tests** in a new `Fiszki.McpServer.Tests` project with `WebApplicationFactory`, the
  in-memory database and a test signing key. The tests issue their own JWTs and send JSON-RPC requests
  to `/mcp` over the factory's `HttpClient`, as a host does over the Streamable HTTP transport, so the
  status codes and `WWW-Authenticate` headers of 401 and 403 can be checked. They cover each scenario of
  the `mcp-server` spec, both tools end to end, the structured content of both tools checked against
  their declared output schema (D7: required properties and types, for the leader and for active and
  archived flashcards), that every tool names a view resource that is listed with the Apps MIME type and
  contains no `http://` or `https://` references (D11), and that a server with a missing or malformed
  issuer or resource address refuses to start.
- CI runs the new test project in the unit-test job.

### D10: Deployment

- A second Azure Web App named **`fiszki-mcp`** (decided 2026-12-03) runs `Fiszki.McpServer`. Its MCP
  endpoint is **`https://fiszki-mcp.azurewebsites.net/mcp`**; this is the address users enter in Claude or
  VS Code. Configuration:

  | App | Setting | Value |
  |---|---|---|
  | `Fiszki` | `OAuth__Issuer` | `https://fiszki.azurewebsites.net/` |
  | `Fiszki` | `OAuth__Resources__0` | `https://fiszki-mcp.azurewebsites.net/mcp` |
  | `fiszki-mcp` | `OAuth__Issuer` | `https://fiszki.azurewebsites.net/` |
  | `fiszki-mcp` | `Mcp__ResourceUrl` | `https://fiszki-mcp.azurewebsites.net/mcp` |
  | `fiszki-mcp` | `ConnectionStrings__FiszkiDatabase` | the same database as `Fiszki` |

  The resource address must be identical in all three places (web app, MCP server, what the user
  enters), path included and without a trailing slash; the issuer keeps its trailing slash, as in the
  tokens' `iss`.

  **As created on 2026-12-03:** `fiszki-mcp` runs on **Linux** in its own **Free (F1)** plan
  `ASP-Fiszkigroup-a1f6` (resource group `Fiszki_group`, Poland Central), with HTTPS only and SCM basic
  authentication on for the publish profile. The Azure portal now always gives new apps a unique default
  host name with a hash (`fiszki-mcp-<hash>.polandcentral-01.azurewebsites.net`) and has no switch to turn
  it off, so the app was created with the Azure CLI (`az webapp create` without `--domain-name-scope`),
  which keeps the classic `fiszki-mcp.azurewebsites.net`. Because Azure ends TLS in front of a Linux app,
  `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` is set, so the app sees requests as HTTPS (the SDK builds
  the `resource_metadata` address in the 401 from the request). The database connection string (the app
  setting `ConnectionStrings__FiszkiDatabase`) and the repository secret `AZURE_MCP_WEBAPP_PUBLISH_PROFILE`
  with the app's publish profile were in place on 2026-12-11. Two Azure subscriptions are named
  `Fiszki subscription`; `az` commands for `fiszki-mcp` pass the one that holds `Fiszki_group` with
  `--subscription`.

  When the push has no usable `before` commit (a new branch, or the zero SHA), everything counts as
  changed. The MCP deploy job runs on a push to `main` when `required-status-check` succeeded and
  `mcp=true`. A manual run of the workflow on `main` with the input `deploy_mcp` set deploys the MCP server
  regardless of changes, after the build and the unit tests, for example after its Azure settings changed.

  Alternative: deploy on every push like the web app. Simpler and always in sync, but it restarts the
  MCP server on every merge, also for UI or documentation changes. The risk of the chosen way is a path
  that matters but is not listed; the list above covers every project the server references.

### D11: A view for every tool, starting with the leaderboard view

Every tool links an MCP App view (spec `mcp-server`, "Every tool has a view"). The leaderboard view is
`ui/leaderboard.html`, built and registered like the flashcard view (D8): an embedded resource
`ui://fiszki/leaderboard.html` with `McpApps.HtmlMimeType`, linked with `[McpAppUi]` on `get_leaderboard`,
inline CSS and plain JavaScript, `textContent` only, the same handshake, theme handling and size
reporting, and the text block shown when the result is a tool error.

- Layout: a summary card for the caller (position, points, flashcards, learned flashcards, learning
  progress as a bar, and the gap to the user above or "You lead the ranking"), then a table of the page
  with the caller's row highlighted and the first three positions marked, and "Page X of Y" under it.
- The view shows only the page in the result and calls no tools itself. Another page is asked for in the
  chat, and the model calls the tool again. The view then sends no `tools/call` requests, and hosts show
  no approval prompts for them.
- The two views share colors and handshake code by copy. Sharing them would need the build step D8
  rejected; with two small views a copy is cheaper. A third tool is the point to revisit this.
- An integration test requires every tool in `tools/list` to name a `ui://fiszki/` resource that the
  server serves with the Apps MIME type, so a new tool without a view fails the build.

Alternative: one view for both tools that switches on the shape of `structuredContent`. Fewer files, but
every change to one tool's view risks the other, and the resource's title and description could not
describe what it shows.

## Risks / Trade-offs

- [The Apps extension APIs are experimental and may change] → Pin 2.4.0, suppress the experimental
  diagnostic only in `Fiszki.McpServer.csproj`, and review the release notes on upgrade.
- [Hosts implement MCP Apps differently, or not at all] → The text form is always complete. The views are
  checked by hand in VS Code and in Claude before release.
- [The structured content and its generated output schema can drift apart] → Integration tests check both
  tools' structured content against the declared output schema (D7, D9).
- [Flashcard content written by users reaches a model and could carry prompt injection, more so when an
  administrator reads another user's cards] → All tools are read-only, so injected instructions cannot
  change data through this server. The text form presents the flashcards as quoted data, and the views
  never run content.
- [Data leaves Fiszki for the AI provider] → The consent page from change `add-oauth-authorization-server`
  says so before any token is issued.
- [A disconnect takes up to 15 minutes to take effect] → Bounded by the token lifetime, and stated in the
  `connected-apps` spec.
- [Changing the publish step could change the web app's deploy artifact] → The task compares the new
  `./publish/web` folder with the old output before merging.
- [Administrators are set by hand in the database] → Few users need it, and every read of another user's
  flashcards is logged (D6).

## Migration Plan

1. Deploy change `add-oauth-authorization-server` and confirm a token can be issued.
2. Create the Azure Web App `fiszki-mcp` with the Azure CLI (the portal cannot give the classic host
   name any more) and set its configuration (D10). Done: the app and its settings on 2026-12-03, the
   database connection string and the publish profile secret by 2026-12-11. The web app's `OAuth:Resources` already holds
   `https://fiszki-mcp.azurewebsites.net/mcp`.
3. Merge this change. CI publishes both apps and deploys each to its Web App.
4. Check the deployed server with the MCP Inspector, then connect from VS Code and Claude.
5. Rollback: stop the MCP Web App and remove its address from `OAuth:Resources`, so no new tokens are
  issued for it. The web app is not affected.

## Open Questions

None. The name and address of the MCP Web App were decided on 2026-12-03 (D10).
