---
title: Application logging (log events, what a log may contain, where logs go)
type: architecture
summary: How the website and the MCP server log what they do - source-generated log events with stable names and ids per area, the rules on what a log may contain (no credentials or user content, users only by account id and masked email), the library levels, and where logs go (console always, Loki locally, Grafana Cloud for the deployed applications when configured), with the event catalog by area.
tags: [logging, logs, log-events, structured-logging, event-name, event-id, loggermessage, ilogger, privacy, masked-email, credentials, loki, grafana-cloud, otlp, log-export, log-levels, warning, error, audit, page-action-failed, oauth-errors, mcp-logs, sign-in-logs]
sources:
  - Observability/TelemetrySetup.cs
  - Observability/LogEventNameProcessor.cs
  - Fiszki.McpServer/Observability/TelemetrySetup.cs
  - Fiszki.McpServer/Observability/LogEventNameProcessor.cs
  - appsettings.json
  - Fiszki.McpServer/appsettings.json
  - .editorconfig
  - Components/PageLog.cs
  - Fiszki.Services/Hosting/StartupLog.cs
  - Fiszki.Services/Hosting/DatabaseStartupCheck.cs
  - Fiszki.Services/Services/AccountLog.cs
  - Fiszki.Services/Services/EmailMasker.cs
  - Fiszki.Services/Services/UserService.cs
  - Fiszki.Services/Services/LoginAttemptLimiter.cs
  - Fiszki.Services/Services/UserOpenRouterKeyService.cs
  - Fiszki.Services/Services/FlashcardService.cs
  - Fiszki.Services/Services/GenerationService.cs
  - Fiszki.Services/Services/AiGeneration/OpenRouterFlashcardProposalGenerator.cs
  - Fiszki.Services/Services/AiGeneration/AiGenerationAvailability.cs
  - Fiszki.Services/Services/OpenRouter/OpenRouterChatService.cs
  - Fiszki.Services/Services/UserFlashcardsService.cs
  - Authentication/CustomAuthStateProvider.cs
  - AiGeneration/AiGenerationStartup.cs
  - OAuth/Handlers/LogOAuthErrorResponses.cs
  - OAuth/Endpoints/AuthorizationEndpoint.cs
  - OAuth/Endpoints/TokenEndpoint.cs
  - OAuth/ConnectedApps/ConnectedAppsService.cs
  - OAuth/Setup/OAuthServerSetup.cs
  - Fiszki.McpServer/Authentication/McpAuthenticationSetup.cs
  - Fiszki.McpServer/Authentication/ScopeCheckMiddleware.cs
  - Fiszki.McpServer/Tools/FiszkiTools.cs
  - Fiszki.ArchitectureTests/LoggingConventionTests.cs
  - Fiszki.Tests/Integration/Observability/LoggingTests.cs
  - Fiszki.Tests/Integration/Observability/LogPrivacyTests.cs
  - Fiszki.Tests/Integration/Observability/LibraryLogPrivacyTests.cs
  - Fiszki.Tests/Integration/Observability/ApplicationLoggingTests.cs
  - Fiszki.McpServer.Tests/LoggingTests.cs
  - openspec/specs/observability/spec.md
  - openspec/changes/archive/2026-12-23-add-log-export/design.md
  - openspec/changes/archive/2026-12-23-add-application-logging/design.md
  - README.md
verified_commit: 1fa125982ec830e9b3ba99bb9ad0665f4e79101a
confidence: high
---

# Application logging (log events, what a log may contain, where logs go)

## Responsibility

Makes the logs of the website and the MCP server answer three questions about anything that happened: what,
to which account, and why. It comes from changes `add-log-export` and `add-application-logging` (archived on
2026-12-23), whose requirements are in `openspec/specs/observability/spec.md`. Metrics and traces are a
separate concern, see [[local-observability]].

It is **not** an audit trail: logs are diagnostic, and every destination keeps them only for a limited time.

## Rules

- **No credentials and no user content, anywhere.** A log, whether written to the console or sent, never
  contains a password, an access or refresh token, an authorization code, a client secret, an OpenRouter key,
  a cookie, a request or response body, a query string value other than an OAuth client id, flashcard text,
  the source text of a generation or an answer of the AI model (requirement "No credentials or user content in
  logs"). Integration tests run the flows that handle these values with distinctive values and search every
  record the exporter receives, message, attributes, exception and stack trace included
  (`Fiszki.Tests/Integration/Observability/LogPrivacyTests.cs` `NoSecretValueUserContentOrFullAddress_ReachesTheExportedLogs`,
  `Fiszki.McpServer.Tests/LoggingTests.cs` `NeitherTheTokenNorAFullAddress_ReachesTheExportedLogs`).
- **Users only by account id and masked email.** A log names a user by the account id (a GUID) and, where an
  address is involved, by the address masked as on the leaderboard (`jan.kowalski@example.com` becomes
  `ja***@example.com`). A value typed as an email address that is not one, such as a password typed into the
  email field, becomes `(not an email)`, so not even its first characters are logged (requirement "How users
  are identified in logs"; `Fiszki.Services/Services/EmailMasker.cs` `MaskForLog`). Only `Fiszki.Services`
  logs events that involve an address; the hosts log ids. Pages use the `NameIdentifier` claim, never the
  `Name` claim, which holds the address.
- **Levels.** Information for a change of state or a decision (signed in, flashcard saved, token issued);
  Warning for an expected refusal or a failure of something outside the application (wrong password,
  throttled, key rejected, OpenRouter refused a call, OAuth request refused); Error for an unexpected
  exception, logged once where it is handled; Critical when the application cannot do its job (OAuth keys
  unusable); Debug for reads and details, which are not written by default (requirement "Routine reads are not
  logged above Debug").
- **Frameworks and libraries only from Warning.** `appsettings.json` of both hosts sets `Microsoft`, `System`,
  `OpenIddict` and `ModelContextProtocol` to Warning (`Microsoft.Hosting.Lifetime` stays at Information for start
  and stop). Until change `move-database-to-azure-sql` it also set `Npgsql`; SqlClient writes nothing through
  `ILogger`, and EF Core's own database categories fall under `Microsoft`. These levels apply for the console and the export alike (requirement "Which logs are sent").
  OpenIddict writes the parameters of the requests it handles, `state` and `code_challenge` included, at
  Information, so the console in the Development environment no longer shows EF Core commands either; they are
  in the traces. At Warning and above, OpenIddict, JwtBearer and the MCP SDK were checked to write nothing
  secret during failing OAuth and MCP requests (`Fiszki.Tests/Integration/Observability/LibraryLogPrivacyTests.cs`
  `FailingOAuthRequests_LeaveNoRequestValueInTheExportedLogs`).
- **Every event has a stable name and id.** Each event is a source-generated `[LoggerMessage]` method; its
  name is the method name and its id lies in the range of its area. A convention test checks that ids and names
  are unique across the website, the services and the MCP server and that ids lie in 1000-7999
  (`Fiszki.ArchitectureTests/LoggingConventionTests.cs` `LoggingConventionTests`; requirement "Log events have
  stable names"). The analyzers CA1848 and CA2254 are warnings (`.editorconfig`), so a plain
  `logger.LogInformation("...")` call shows up in the build.
- **The applications keep working when logs cannot be sent.** The export runs in batches in the background;
  what cannot be sent is dropped (requirement "Applications keep working without the stack").

## Where logs go

```
 website / MCP server                       console (always, every environment)
 ILogger ---- [LoggerMessage] events ----->  +
               |
               | only when OTEL_EXPORTER_OTLP_LOGS_ENDPOINT is set (any environment)
               v
        LogEventNameProcessor (adds event.name)
               |
               v  OTLP over HTTP (protobuf)
        local: Loki in monitoring/ (http-telemetry profile, test-mode.sh)
        deployed: Grafana Cloud (settings outside the repository)
```

- **The switch is the logs endpoint.** `Observability/TelemetrySetup.cs` `IsLogExportEnabled` (and its copy
  in the MCP server) adds the OpenTelemetry logging provider when `OTEL_EXPORTER_OTLP_LOGS_ENDPOINT` holds an
  absolute HTTP or HTTPS address, in **any** environment; a mistyped value switches the export off instead of
  stopping the application (`Fiszki.Tests/Integration/Observability/LoggingTests.cs`
  `AnEndpointThatIsNotAnAddress_SwitchesLogExportOffWithoutStoppingTheWebsite`). Metrics and traces keep
  their own conditions (Development and Test only). The `http-telemetry` launch profiles and `test-mode.sh`
  point to the local Loki (`http://localhost:3100/otlp/v1/logs`); the `http` profiles, the `appsettings`
  files, CI and the integration tests set nothing (requirement "Logs sent to a configured log destination").
- **The hosts set the endpoint themselves.** The OTLP exporter 1.22 applies the signal-specific settings
  (`OTEL_EXPORTER_OTLP_LOGS_ENDPOINT`, `_HEADERS`, `_PROTOCOL`) only through `UseOtlpExporter`, which would
  configure every signal; with a per-signal exporter it ignored them and sent logs to the trace store's port.
  `Observability/TelemetrySetup.cs` `ConfigureLogExporter` therefore reads the three settings and sets them on
  the log exporter; HTTP/protobuf is the default. A test with a real OTLP receiver guards this
  (`Fiszki.Tests/Integration/Observability/LoggingTests.cs` `LogsGoToTheLogsEndpointWithItsHeaders_NotToTheTraceEndpoint`).
- **The deployed applications** send their logs to Grafana Cloud once `OTEL_EXPORTER_OTLP_LOGS_ENDPOINT` and
  `OTEL_EXPORTER_OTLP_LOGS_HEADERS` are set in their settings; the headers setting is URL-decoded
  (`Authorization=Basic%20<credentials>`). The values never enter the repository (`README.md`, section "Logs
  of the deployed applications").
- **What a sent record carries** (requirement "What a sent log record carries"): the service name
  (`fiszki-website`, `fiszki-mcp-server`), the environment (`deployment.environment.name`), the level, the
  component (as the instrumentation scope), the event name (attribute `event.name`, which Loki keeps as
  `event_name`), the rendered message, each value of the message as a field, the trace and span ids when the
  record was written inside a request or a Blazor event, and the exception. Scopes are not sent. Loki 3.7
  drops the OTLP record's own event name field, which is why
  `Observability/LogEventNameProcessor.cs` `LogEventNameProcessor` copies the name into an attribute. Records
  written while handling a request carry its trace id even when no traces are recorded, because ASP.NET Core
  creates the request's activity for logging.

## Event catalog

Ids are the start of the area's range plus the event's position in the catalog of the archived design
(`openspec/changes/archive/2026-12-23-add-application-logging/design.md`, D7). The table names where each group
is raised; the fields are in the design.

| Area (ids) | Events | Raised in |
|---|---|---|
| Startup (1000) | `TestDatabaseUsed`, `TestDataSeeded`, `DatabaseReachable` and `DatabaseUnreachable` (Error), written once by the check after the start (see [[database]]), `DatabaseInitializationFailed` (Critical, test mode only), the five AI setup messages (`OwnKeyProtectionUnavailable` Critical, `OwnKeyProtectionTemporary`, `FakeModelSettingIgnored`, `FakeModelUsed`, `ApplicationKeyMissing`), `OAuthSwitchedOff` (Critical), `PreRegisteredClientReady`, `PreRegisteredClientFailed` | `Fiszki.Services/Hosting/StartupLog.cs` `StartupLog` (shared by both hosts; the database events from `Fiszki.Services/Hosting/DatabaseStartupCheck.cs` `DatabaseStartupCheck`), `OAuth/PreRegisteredClientsSeeder.cs` `PreRegisteredClientsSeeder`, `AiGeneration/AiGenerationStartup.cs` `LogAiGenerationSetup`, `OAuth/Setup/OAuthServerSetup.cs` `UseOAuthAvailability` |
| Accounts and sign-in (2000) | `UserRegistered`, `RegistrationRefused`, `UserSignedIn`, `SignInRefused` (reasons `InvalidInput`, `UnknownAccount`, `WrongPassword`, `InactiveAccount`, `Throttled`), `SignInThrottlingStarted`, `UserSignedOut`, `PasswordChanged`, `PasswordChangeRefused`, `OwnKeySaved`, `OwnKeyRefused`, `OwnKeyRemoved`, `OwnKeyUnreadable` | `Fiszki.Services/Services/UserService.cs` `LoginAsync` and `RegisterAsync`, `Fiszki.Services/Services/LoginAttemptLimiter.cs` `RecordFailure`, `Authentication/CustomAuthStateProvider.cs` `MarkUserAsLoggedOut`, `Fiszki.Services/Services/UserOpenRouterKeyService.cs` `SaveAsync`, `Fiszki.Services/Services/AccountLog.cs` `OwnKeyUnreadable` |
| Flashcards (3000) | `FlashcardCreated`, `FlashcardUpdated`, `FlashcardArchived`, `FlashcardRestored`, `FlashcardDeleted`, `FlashcardChangeRefused` (`InvalidInput`, `NotFound`, `Conflict`), `FlashcardChangeSkipped` (Debug: nothing to change) | `Fiszki.Services/Services/FlashcardService.cs` `FlashcardService` |
| AI generation and OpenRouter (4000) | `GenerationRefused`, `GenerationQueued` (source text length and key source, never the text), `GenerationCompleted` (proposal count, duration), `GenerationFailed` (Warning: OpenRouter refused or the answer was cut short, with the proposals that arrived before), `GenerationFailedUnexpectedly` (Error, with the proposals that arrived before), `GenerationCancelled` (proposals that arrived, duration), `ProposalsSaved`, `ProposalsSaveRefused`, `AiKeyStateReported`, `OpenRouterCompletionCompleted` (model, duration, token counts; for a streamed answer the usage of its last part), `OpenRouterCallRefused` (status and OpenRouter's error code, never the body), `OpenRouterStreamErrorReported` (4029, Warning: an error inside a streamed answer, error code only), `OpenRouterCallFailed` (also a stalled or broken stream), `OpenRouterResponseUnreadable` and `OpenRouterAnswerDoesNotMatchSchema` (path and position only), `StreamedAnswerUnreadable` (4030, Error: the streamed flashcards could not be read, path and position only), `OpenRouterKeyCheckFailed`, Debug details. **No event per arriving flashcard above Debug, and never a flashcard's text** (spec `openspec/specs/observability/spec.md`, requirement "Streamed flashcards are not logged above Debug"; change `refresh-generate-page-with-live-progress`) | `Fiszki.Services/Services/GenerationService.cs` `StartAsync` and `RunAsync`, `Fiszki.Services/Services/OpenRouter/OpenRouterChatService.cs` `CompleteAsync` and `StreamAsync`, `Fiszki.Services/Services/AiGeneration/OpenRouterFlashcardProposalGenerator.cs` `StreamAsync`, `Fiszki.Services/Services/AiGeneration/AiGenerationAvailability.cs` `Report` |
| OAuth and connected apps (5000) | `OAuthErrorReturned` (every error response: endpoint, client id, error code; `access_denied`, `login_required`, `consent_required` at Information, others Warning), `AuthorizationCodeIssued`, `ConsentGranted`, `ConsentDenied`, `AuthorizationRefused`, `TokensIssued`, `TokenRefused`, `RedirectUriRefused`, `ClientMetadataDocumentResolved`, `ClientMetadataDocumentRefused`, `OAuthRateLimited` (path, never the caller's address), `ConsentPageRefused`, `OAuthReturnUrlRefused`, `AppDisconnected`, `AllAppsDisconnected`, `AppRevocationIncomplete`, `OAuthUnavailableRequest` (Debug) | `OAuth/Handlers/LogOAuthErrorResponses.cs` `LogOAuthErrorResponses`, `OAuth/Endpoints/AuthorizationEndpoint.cs` `HandleAsync`, `OAuth/Endpoints/TokenEndpoint.cs` `HandleAsync`, `OAuth/ConnectedApps/ConnectedAppsService.cs` `DisconnectAsync` |
| MCP server (6000) | `McpTokenRejected` (exception type only), `McpAccessRefused`, `McpScopeMissing` (tool and scope), `McpToolCalled` (tool, account id, client id, duration), `McpToolFailed`, `UserFlashcardsLookupRefused` (reason and masked address), `AdministratorReadUserFlashcards` (both account ids), `McpTokenMissing` (Debug) | `Fiszki.McpServer/Authentication/McpAuthenticationSetup.cs` `AddFiszkiMcpAuthentication`, `Fiszki.McpServer/Authentication/ScopeCheckMiddleware.cs` `InvokeAsync`, `Fiszki.McpServer/Tools/FiszkiTools.cs` `GetLeaderboard`, `Fiszki.Services/Services/UserFlashcardsService.cs` `GetByEmailAsync` |
| Pages (7000) | `PageActionFailed` (page, fixed action name, account id, exception) in every general catch block of a page; expected refusals are logged by the services, not the pages | `Components/PageLog.cs` `PageActionFailed` |

The OAuth handler logs the error the client receives, which can differ from the one OpenIddict met internally
(an unreadable code is `invalid_token` inside, `invalid_grant` in the response). The MCP server reads the
client id from the access token's `client_id` claim, which OpenIddict puts in the tokens it issues.

## Interactions

- Shown in: the local Grafana's Logs view (Drilldown -> Logs), Explore with the Loki data source, and the
  *Logs* row of the Fiszki dashboard; a record's trace id links to its trace in Tempo and a trace links back
  to its records, see [[local-observability]].
- Raised by the services and hosts of every area: [[user-login-and-logout]], [[user-registration]],
  [[account-settings]], [[login-throttling]], [[flashcard-archiving]], [[flashcard-deletion]],
  [[manual-flashcard-creation]], [[ai-flashcard-generation]], [[generation-job-flow]],
  [[openrouter-integration]], [[oauth-authorization]], [[connected-apps]], [[mcp-server]],
  [[mcp-flashcards-tool]], [[ci-cd-and-startup]].

## Configuration and wiring

- `Program.cs` and `Fiszki.McpServer/Program.cs` call `AddFiszkiTelemetry`, which adds the logging provider
  when the logs endpoint is set (`Observability/TelemetrySetup.cs` `AddFiszkiTelemetry`).
- Library levels: `appsettings.json` and `Fiszki.McpServer/appsettings.json`, section `Logging:LogLevel`. A
  deployed application can raise a category through its settings (`Logging__LogLevel__<category>`) without a
  new deployment.
- A class that logs declares its events in a nested `private static partial class Log`; Razor pages declare
  them in a code-behind file (`Components/Pages/OAuth/Consent.razor.cs`), because the logging source generator
  does not see the code Razor generates. Events raised by several classes are declared once
  (`Fiszki.Services/Hosting/StartupLog.cs`, `Fiszki.Services/Services/AccountLog.cs`, `Components/PageLog.cs`).
- How to look at the logs locally: `README.md`, section "Local Monitoring (metrics, traces and logs)".

## Related

- [[database]]
- [[local-observability]]
- [[ci-cd-and-startup]]
- [[mcp-server]]
- [[oauth-authorization]]
- [[credential-rules]]
- [[glossary]]
