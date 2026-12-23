---
title: MCP server
type: architecture
summary: The Fiszki MCP server (Fiszki.McpServer), a second ASP.NET Core app that gives AI hosts such as Claude and VS Code read-only Fiszki tools: an OAuth protected resource that accepts only Fiszki access tokens, resolves the caller on every request, checks a scope per tool, returns text plus schema-checked structured content, links an MCP App view to every tool, serves metrics and sends traces only in development and test, and is deployed as its own web app on Azure App Service, only when its inputs changed or on a manual run.
tags: [mcp, model-context-protocol, mcp-server, ai, assistant, claude, vs-code, host, connector, tools, oauth, protected-resource, access-token, jwt, scope, insufficient-scope, structured-content, output-schema, mcp-apps, view, deployment, deploy-mcp, azure, app-service, telemetry, metrics, traces, http-telemetry, logging]
sources:
  - Fiszki.McpServer/Program.cs
  - Fiszki.McpServer/Authentication/McpAuthenticationSetup.cs
  - Fiszki.McpServer/Authentication/ScopeCheckMiddleware.cs
  - Fiszki.McpServer/Tools/FiszkiTools.cs
  - Fiszki.McpServer/Tools/ToolResults.cs
  - Fiszki.McpServer/Tools/FiszkiResources.cs
  - Fiszki.McpServer/Fiszki.McpServer.csproj
  - Fiszki.McpServer/appsettings.json
  - Fiszki.McpServer/Observability/TelemetrySetup.cs
  - Fiszki.McpServer/Properties/launchSettings.json
  - Fiszki.McpServer.Tests/AuthenticationTests.cs
  - Fiszki.McpServer.Tests/CallerTests.cs
  - Fiszki.McpServer.Tests/ScopeAndErrorTests.cs
  - Fiszki.Services/Hosting/DatabaseStartupCheck.cs
  - Fiszki.McpServer.Tests/ConfigurationTests.cs
  - Fiszki.McpServer.Tests/StructuredContentTests.cs
  - Fiszki.McpServer.Tests/ViewTests.cs
  - Fiszki.McpServer.Tests/ObservabilityTests.cs
  - Fiszki.Services/Interfaces/IUserService.cs
  - Fiszki.Services/Services/UserService.cs
  - Fiszki.ArchitectureTests/LayerTests.cs
  - openspec/specs/mcp-server/spec.md
  - .github/workflows/ci-cd.yml
  - README.md
  - Fiszki.Services/Hosting/FiszkiServicesHostOptions.cs
  - Fiszki.McpServer.Tests/OpenRouterSettingsTests.cs
  - Fiszki.McpServer.Tests/LoggingTests.cs
verified_commit: 859cc487957c2cc27606ce0b341d90bef811a48e
confidence: high
---

# MCP server

## Responsibility

`Fiszki.McpServer` is a separate ASP.NET Core application that serves the Model Context Protocol
(MCP), so AI assistants ("MCP hosts", for example Claude and VS Code) can read Fiszki data for a
signed-in Fiszki user. It offers exactly two read-only tools, [[mcp-leaderboard-tool]] and
[[mcp-flashcards-tool]] (`openspec/specs/mcp-server/spec.md`, requirement "MCP endpoint and tool list";
`Fiszki.McpServer.Tests/ScopeAndErrorTests.cs` `ToolsList_ShowsBothToolsMarkedReadOnly_ToAnyValidToken`).
No tool creates, changes or deletes data (requirement "Read-only access").

It is **not** part of the website: it has its own host, its own web app on Azure App Service and its
own deploy job, and it reads the same database through the same services (see "Interactions").

## Structure

```
 MCP host (Claude, VS Code)
        |  Streamable HTTP, POST /mcp, Bearer access token from the Fiszki website
        v
 Fiszki.McpServer
   JWT bearer validation + caller check     Authentication/McpAuthenticationSetup.cs
   scope check per tool (HTTP 403)          Authentication/ScopeCheckMiddleware.cs
   tools                                    Tools/FiszkiTools.cs
   views (MCP Apps resources)               Tools/FiszkiResources.cs, ui/*.html
        |  direct calls, as the website does
        v
 Fiszki.Services  ->  Fiszki.Database  ->  SQL Server (in-memory in the Test environment)
```

- **Endpoint.** One MCP endpoint at `/mcp`, stateless Streamable HTTP, protected by
  `RequireAuthorization` (`Fiszki.McpServer/Program.cs`). Stateless because the tools make no requests
  back to the host, so the server keeps no session and can restart freely. In the Development and Test
  environments only, the server also serves `/metrics` to anyone without a token; it carries no Fiszki
  data, and `/mcp` still requires one (`Fiszki.McpServer/Observability/TelemetrySetup.cs` `MapFiszkiMetrics`;
  `Fiszki.McpServer.Tests/ObservabilityTests.cs` `TheMcpEndpoint_StillRequiresAToken`; see
  [[local-observability]]).
- **Tools.** `Fiszki.McpServer/Tools/FiszkiTools.cs` `GetLeaderboard` and `GetUserFlashcards`, both
  marked read-only, idempotent and closed-world. Each catches unexpected failures and returns the tool
  error `Fiszki.McpServer/Tools/ToolResults.cs` `GenericError` ("The request could not be completed.
  Please try again later.") without exception details (requirement "Errors reveal no internals";
  `Fiszki.McpServer.Tests/ScopeAndErrorTests.cs` `UnexpectedFailure_IsAGenericToolError_WithoutTechnicalDetails`).
- **Result shape.** Every successful result carries a readable text block **and** structured content
  with a declared output schema (`Fiszki.McpServer/Tools/ToolResults.cs` `Success`). Hosts differ in
  which part they show the model, so each part is complete on its own.
- **Views.** Every tool links an MCP App view, an HTML page that hosts with MCP Apps show in the chat
  instead of text (see "Views").

## Interactions

### Authentication: an OAuth protected resource

The website is the OAuth authorization server (it issues the access tokens; see [[oauth-authorization]]).
The MCP server only validates them
(`Fiszki.McpServer/Authentication/McpAuthenticationSetup.cs` `AddFiszkiMcpAuthentication`):

- **No or bad token: 401.** The answer names the protected resource metadata at
  `/.well-known/oauth-protected-resource/mcp`, which names the website as authorization server and lists
  the scopes `leaderboard:read` and `flashcards:read` (requirements "Protected resource metadata" and
  "Requests without a valid token"; `Fiszki.McpServer.Tests/AuthenticationTests.cs`
  `NoToken_Is401_PointingAtTheResourceMetadata`, `ProtectedResourceMetadata_NamesTheResourceTheIssuerAndTheScopes`).
- **What is checked.** Issuer, signature (keys discovered from the website), audience equal to the
  configured MCP address, and lifetime with 30 seconds of clock skew (requirement "Token audience";
  tests `ExpiredToken_Is401`, `TokenFromAnotherIssuer_Is401`, `TokenForAnotherResource_Is401`,
  `TokenWithTheRightIssuerButAForeignSignature_Is401`).
- **The caller.** The token's `sub` is the Fiszki user id. On every request the server checks that
  this user exists and is active, so a deactivated account loses access at once even with a valid
  token. The check goes through the services like any other read
  (`Fiszki.McpServer/Authentication/McpAuthenticationSetup.cs` `RequireActiveUserAsync` calls
  `Fiszki.Services/Services/UserService.cs` `IsActiveAsync`, an untracked query, so a change made a
  moment ago counts; requirement "Token user must be an active user"; `Fiszki.McpServer.Tests/CallerTests.cs`
  `UserDeactivatedWhileTheTokenIsValid_LosesAccessAtOnce`). Tools read the id with
  `Fiszki.McpServer/Authentication/McpAuthenticationSetup.cs` `CallerId`. The role is **not** taken from
  the token; the flashcards tool reads it from the database on each call.
- **Scope per tool: 403.** HTTP middleware reads the JSON-RPC `tools/call` and compares the tool name
  with a fixed map (`get_leaderboard` needs `leaderboard:read`, `get_user_flashcards` needs
  `flashcards:read`). A missing scope answers HTTP 403 with `insufficient_scope` and the scope, so the
  host can ask for more access; `tools/list` shows both tools to any valid token
  (`Fiszki.McpServer/Authentication/ScopeCheckMiddleware.cs` `InvokeAsync`, `RequiredScopes`; requirement
  "Scope check per tool"; `Fiszki.McpServer.Tests/ScopeAndErrorTests.cs` `MissingScope_Is403_NamingTheScope`).
- **Tokens stay here.** The server forwards the token to no other service and reads its data from the
  database itself (requirement "Tokens stay with the server").

### Data: the same services as the website

`Fiszki.McpServer/Program.cs` registers `FiszkiDbContext` (SQL Server with retries on transient failures, or
the in-memory database `FiszkiMcpTestDb` in the `Test` environment; see [[database]]) and calls `AddFiszkiServices`, like the website, so the
ranking, points, masking and access rules cannot drift apart. It passes the default host options
(`Fiszki.Services/Hosting/FiszkiServicesHostOptions.cs` `FiszkiServicesHostOptions`), so it never uses the
fake AI model; the AI and own-key services are registered but never called, and neither a missing OpenRouter
key nor a missing encryption key stops it from starting
(`Fiszki.McpServer.Tests/OpenRouterSettingsTests.cs` `InProduction_WithoutOpenRouterKeys_TheServerStartsAndAnswers`). The tools call `ILeaderboardService`
(see [[leaderboard]]) and `IUserFlashcardsService` (see [[mcp-flashcards-tool]]), and the caller check
calls `IUserService`. No code of the server queries the database itself; only `Program.cs` registers
the context and, outside the Test environment, the database check that runs after the start
(`Fiszki.Services/Hosting/DatabaseStartupCheck.cs` `AddDatabaseStartupCheck`). An architecture test enforces this, and also that
the server never uses the website's code (`Fiszki.ArchitectureTests/LayerTests.cs`
`Hosts_do_not_read_or_write_data_themselves`, `MCP_server_does_not_depend_on_the_website`; see
[[application-layers]]). The server never adds migrations; a schema change must reach the database
before either app is deployed.

### Structured content matches the output schema

The output schema is generated from the result records, and it lists every property as required
(nullable ones with a `null` type). Structured content is therefore serialized with options that keep
null properties instead of leaving them out (`Fiszki.McpServer/Tools/ToolResults.cs` `StructuredOptions`),
for example `archivedAt: null` on an active flashcard and `rivalMaskedEmail: null`, `pointsGap: null`
for the leader (requirement "Structured content matches the output schema";
`Fiszki.McpServer.Tests/StructuredContentTests.cs`
`Leaderboard_ForTheLeader_SendsNullForTheUserAbove_AndMatchesTheOutputSchema`,
`Flashcards_SendNullAsTheArchivingDateOfActiveCards_AndMatchTheOutputSchema`). The tests check the
content against the schema from `tools/list` with a small checker (required properties and types).

### Views (MCP Apps)

- Every tool names a `ui://fiszki/` resource served with the MCP Apps MIME type
  `text/html;profile=mcp-app`: `ui://fiszki/leaderboard.html` and `ui://fiszki/flashcards.html`
  (`Fiszki.McpServer/Tools/FiszkiResources.cs` `LeaderboardView`, `FlashcardsView`;
  requirement "Every tool has a view"; `Fiszki.McpServer.Tests/ViewTests.cs` `EveryTool_HasAViewServedWithTheMcpAppsMimeType`,
  which fails for a new tool without a view).
- Each view is one self-contained HTML file under `Fiszki.McpServer/ui/`, embedded in the assembly: no
  external scripts, styles, fonts or images, and data written only as text, never parsed as markup. It
  follows the host's light or dark theme and shows a tool error's message instead of an empty view
  (requirements "Views are self-contained and show data as text" and "Tool errors in a view";
  `Fiszki.McpServer.Tests/ViewTests.cs` `View_LoadsNothingFromOutside_NeverParsesContentAsMarkup_AndShowsToolErrors`).
- The views talk to the host with the MCP Apps handshake over `postMessage` and render the structured
  content of the tool result. Hosts without MCP Apps (for example Claude Code) show the text form.

## Configuration and wiring

- **Settings.** `OAuth:Issuer` (the website, with its trailing slash, as in the tokens' `iss`),
  `Mcp:ResourceUrl` (this server's `/mcp` address, without a trailing slash, as in the tokens' `aud`)
  and the connection string `FiszkiDatabase` (`Fiszki.McpServer/appsettings.json`). A missing or
  malformed issuer or resource address stops the server at startup, and plain HTTP is refused outside
  local development and tests (`Fiszki.McpServer/Authentication/McpAuthenticationSetup.cs` `Validate`;
  `Fiszki.McpServer.Tests/ConfigurationTests.cs` `InvalidSetting_StopsTheServerAtStartup_NamingTheSetting`).
- **Packages.** `ModelContextProtocol.AspNetCore` and `ModelContextProtocol.Extensions.Apps` pinned to
  2.4.0; the Apps APIs are experimental (`Fiszki.McpServer/Fiszki.McpServer.csproj`).
- **Deployment.** Its own production web app on Azure App Service. CI publishes the MCP server into its
  own artifact on main and deploys it only when something it is built from changed (`Fiszki.McpServer/`,
  `Fiszki.Services/`, `Fiszki.Database/`, the workflow file, the SDK and NuGet settings) and the push's
  required status check passed, or on a manual run on main with the `deploy_mcp` input once the build and
  unit tests passed (`.github/workflows/ci-cd.yml` jobs `changes` and `deploy-mcp`). The `deploy-mcp`
  condition starts with `always()` and did not change when the browser tests moved to pull requests only,
  so it never waits for browser tests on main; see [[ci-cd-and-startup]].
- **Connecting a host.** `README.md` (section "MCP Server") gives the address and describes adding it as a
  custom connector in Claude, as an HTTP server in VS Code or in Claude Code; the host then opens the Fiszki
  sign-in and consent pages.
- **Telemetry (local only).** In Development and Test the server collects OpenTelemetry metrics, the MCP
  SDK's among them (`mcp_server_operation_duration_seconds` by JSON-RPC method), and, when
  `OTEL_EXPORTER_OTLP_ENDPOINT` is set, sends traces in which every MCP request has a span with
  `mcp.method.name` and, for a tool call, `gen_ai.tool.name`, and no span holds the access token
  (`Fiszki.McpServer/Observability/TelemetrySetup.cs` `AddFiszkiTelemetry`, `McpSdkTelemetry`;
  `Fiszki.McpServer.Tests/ObservabilityTests.cs`
  `AToolCall_IsTracedWithItsMethodAndToolName_AndNoSpanCarriesTheToken`). The `http-telemetry` launch
  profile sets that endpoint (`Fiszki.McpServer/Properties/launchSettings.json`); the deployed server
  collects no metrics or traces. See [[local-observability]].
- **Logs.** The server sends its logs over OTLP wherever `OTEL_EXPORTER_OTLP_LOGS_ENDPOINT` is set (locally the
  `http-telemetry` profile, deployed to Grafana Cloud). It logs a rejected token (`McpTokenRejected`, the
  exception type only), refused access (`McpAccessRefused`), a missing scope with the tool and the scope
  (`McpScopeMissing`), each tool call with the tool, account id, client id (the token's `client_id` claim) and
  duration (`McpToolCalled`), failures (`McpToolFailed`) and, through the shared service, refused lookups and
  administrators' reads; never the token or a full address (`Fiszki.McpServer/Tools/FiszkiTools.cs` `Log`,
  `Fiszki.McpServer.Tests/LoggingTests.cs` `NeitherTheTokenNorAFullAddress_ReachesTheExportedLogs`). See
  [[application-logging]].
- **Tests.** `Fiszki.McpServer.Tests` hosts the server in memory with a test signing key and sends
  JSON-RPC requests to `/mcp`, as a host does; CI runs it in the unit-test job.

## Related

- [[database]]
- [[mcp-leaderboard-tool]]
- [[mcp-flashcards-tool]]
- [[application-layers]]
- [[ci-cd-and-startup]]
- [[user-entity]]
- [[flashcard-ownership]]
- [[oauth-authorization]]
- [[connected-apps]]
- [[local-observability]]
