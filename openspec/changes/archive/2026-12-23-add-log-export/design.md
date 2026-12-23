# Design

## Context

See proposal.md for why. The current state that shapes the approach:

- Both hosts register OpenTelemetry metrics and traces in a `TelemetrySetup` class of their own (change
  `add-local-observability`, design D8), only in the Development and Test environments. Traces also need
  `OTEL_EXPORTER_OTLP_ENDPOINT`, which only the `http-telemetry` launch profiles and `test-mode.sh` set. For
  logs, the hosts keep the default ASP.NET Core providers (console, debug, event source), so nothing is exported.
- CI and `test-mode.sh` run the website in the Development environment (recorded in the `add-local-observability`
  design, Context): CI loads `appsettings.Development.json`, so that file must not carry an endpoint.
- Log statements today: about 40 `ILogger` calls in 12 files, mostly around OpenRouter and generation, and about
  25 `Console.WriteLine` calls (startup in `Program.cs`, `TestDataSeeder`, six pages). No page uses `ILogger`.
  The statements that break the new rules are listed in D7.
- `Logging:LogLevel` in the `appsettings` files: `Default` Information and `Microsoft.AspNetCore` Warning
  (the Test file also sets EF Core to Warning). So EF Core database commands reach the console at Information in
  the Development environment, and so do OpenIddict's request logs, which carry request parameters.
- `EmailMasker` (internal, in `Fiszki.Services.Services`) masks the addresses on the leaderboard. The
  architecture test `Hosts_use_services_through_their_interfaces` keeps both hosts out of that namespace.
- The OTLP exporter 1.22 knows the signal-specific settings `OTEL_EXPORTER_OTLP_LOGS_ENDPOINT`, `_HEADERS` and
  `_PROTOCOL` (found in the assembly), but applies them by itself only through `UseOtlpExporter`, which configures
  every signal at once. With a per-signal `AddOtlpExporter` it ignores them and falls back to the general settings
  or the default `localhost:4318` (found during implementation with the SDK's self-diagnostics; see D2).
- Tempo accepts traces only. Loki 3 accepts OTLP logs over HTTP under `/otlp`.
- The deployed applications have monitoring configured outside the repository. This change gives them a log
  destination through their settings and changes nothing else in the cloud resources.

## Goals / Non-Goals

**Goals:**
- The logs of both applications can be searched in Grafana: locally in the stack, and for the deployed
  applications in Grafana Cloud, through one code path.
- No credential and no user content leaves an application in a log, checked by tests on what the exporter
  receives, not only on the code that writes the logs.
- One convention that every later log statement follows.

**Non-Goals:**
- The log events of each area: change `add-application-logging`.
- Metrics and traces of the deployed applications.
- A different console log format, or any change to the logs the hosting platform keeps on its own.
- Alerting, dashboards in Grafana Cloud, or retention beyond what each destination offers.
- An audit trail. These logs are diagnostic and kept for a limited time.

## Decisions

### D1. Logs through the OpenTelemetry logging provider, straight to the destination over OTLP

Each host's `TelemetrySetup` adds the OpenTelemetry logging provider (`builder.Logging.AddOpenTelemetry`) with
the OTLP exporter, sharing the resource (`service.name`) with metrics and traces. There is no collector:
locally the applications send straight to Loki, and the deployed applications straight to Grafana Cloud.

- *Alternative: Serilog with a Loki sink.* Rejected: a second logging pipeline next to OpenTelemetry, with more
  packages and its own configuration format, while the OpenTelemetry SDK is already in both hosts.
- *Alternative: an OpenTelemetry Collector or Grafana Alloy in the stack.* The `add-local-observability` design
  (D5) expected a collector to become useful once logs were added. Reconsidered: there is still nothing to
  process, and the deployed applications would not use it, because it runs on the developer machine. It would be
  one more container doing the routing that two settings already do.
- *Alternative: collect the console output (Promtail or Alloy reading it).* Rejected: the applications run on
  the host, not in containers, and the structure of each record would be lost.
- *Alternative: Application Insights for the deployed applications.* Rejected by the user on 2026-12-22 in
  favour of Grafana Cloud: the same Grafana and the same query language locally and for the deployed
  applications, and one exporter path.

### D2. Log export switched on by the logs endpoint, in any environment

A host adds the OTLP export of logs when `OTEL_EXPORTER_OTLP_LOGS_ENDPOINT` is not empty, whatever the
environment. Metrics and traces keep their own conditions (Development or Test, and for traces the general
endpoint): the logs endpoint switches nothing else on.

- *Why the signal-specific setting and not the general one:* the general endpoint points to Tempo over gRPC,
  which accepts no logs, and Loki accepts OTLP over HTTP only. Using the general endpoint for logs would send
  logs to Tempo, or traces to Loki.
- The hosts read the three logs settings themselves and set them on the logs exporter: the endpoint, the
  headers and the protocol. The exporter would not apply them with a per-signal `AddOtlpExporter` (Context), and
  `UseOtlpExporter` would also export traces and metrics wherever logs go.
- Protocol: HTTP/protobuf unless `OTEL_EXPORTER_OTLP_LOGS_PROTOCOL` is `grpc`, since both destinations accept
  HTTP. The endpoint is the full URL of the logs path.
- An endpoint that is not an absolute HTTP or HTTPS address counts as not configured: a mistyped setting stops the
  export, not the application.
- Where it is set: the `http-telemetry` profiles of both hosts (`http://localhost:3100/otlp/v1/logs`),
  `test-mode.sh` (exported with that default unless already set, like the trace endpoint), and the settings of
  the deployed applications together with `OTEL_EXPORTER_OTLP_LOGS_HEADERS` (D10).
- Where it is not set: the `http` profiles, every `appsettings` file (CI loads the Development file) and the
  integration tests, except the tests that set it to a closed port to check what is exported, as the tracing
  tests do.
- *Alternative: on only in Development and Test, like metrics and traces.* Rejected: sending the deployed
  applications' logs is the point (user decision, 2026-12-22).
- *Alternative: a separate on/off setting.* Rejected for the same reason as in `add-local-observability` D6: the
  endpoint has to be configured anyway, so its presence is the switch.
- Without the endpoint no OTLP export of logs is added at all, so CI and the integration tests behave as today.

### D3. What a record carries

- Resource: `service.name` (`fiszki-website`, `fiszki-mcp-server`, as today) and `deployment.environment.name`,
  the host's environment name.
- `IncludeFormattedMessage = true`: Loki and Grafana show the rendered message as the log line. The values of
  the message are sent as attributes in any case.
- `IncludeScopes = false`: the ASP.NET Core scopes repeat the request path and the connection and request ids,
  while the trace context is already on the record. Leaving scopes out also means fewer fields to check for
  privacy. A statement that needs an identifier carries it as one of its values (D5, D6).
- Trace and span ids come from the current activity. Locally they link a record to its trace in Tempo. The
  deployed applications record no traces. Whether their records still carry a request's trace id (the runtime
  can create a request activity for logging alone) is checked once deployed. It would help to group the logs of
  one request, but nothing depends on it.
- Event id and event name are sent as fields. If the exporter sends them only when
  `OTEL_DOTNET_EXPERIMENTAL_OTLP_EMIT_EVENT_LOG_ATTRIBUTES` is on, the hosts turn that setting on in
  `appsettings.json`. This is checked against live output.
  - Checked against a raw OTLP export: the event name is sent by default, as the record's event name, and so is
    the category, as the instrumentation scope. The event id is not sent. The name is what searches use (spec),
    so the id stays in the application.
  - Checked against live Loki 3.7 (task 5.2): Loki does not keep the record's event name, and the experimental
    setting adds only `logrecord.event.id`. So both hosts register a small processor before the exporter that
    copies the event name into the attribute `event.name` (the OpenTelemetry semantic convention), which Loki keeps
    as `event_name`. It works the same with Grafana Cloud, and the experimental setting stays off.
  - Also seen live: records written while handling a request carry its trace id even when no traces are recorded,
    because ASP.NET Core creates the request's activity for logging. So the deployed applications' logs of one
    request can be grouped by `trace_id`.
- Exceptions: type, message and stack trace, as the exporter sends them by default.

### D4. Which logs are written and sent: library levels in `appsettings.json`

`Logging:LogLevel` in `appsettings.json` of both hosts adds Warning for the frameworks and libraries:
`Microsoft` (with `Microsoft.Hosting.Lifetime` kept at Information for start and stop), `System`, `OpenIddict`,
`ModelContextProtocol` and `Npgsql`. Fiszki's own categories stay under `Default` (Information).

- In the general section, so the console and the export get the same set. The content rules (spec, "No
  credentials or user content in logs") cover the console too. OpenIddict writes the parameters of the requests
  it handles at Information, `state` and `code_challenge` included, so OpenIddict has to stay below Information
  for every provider, not only for the export.
- In `appsettings.json`, so every environment gets it. The Development and Test files override only the keys
  they already set.
- Consequence: the Development console no longer shows EF Core's database commands at Information. The traces
  show them with their duration (`add-local-observability` D7).
- A deployed application can raise a category for a closer look through its settings
  (`Logging__LogLevel__<category>`) without a new deployment.
- The OAuth decisions OpenIddict made at Information are logged by Fiszki's own events instead (change
  `add-application-logging`).
- *Alternative: levels only for the OpenTelemetry provider (`Logging:OpenTelemetry:LogLevel`).* Rejected: the
  console would still carry the OAuth request parameters that the spec now rules out.
- What OpenIddict and the MCP SDK write at Warning and above is checked in a task before the levels are kept.
  - Checked during implementation (task 4.3, tests `LibraryLogPrivacyTests` and the MCP server's
    `LogPrivacyTests`, which stay as guards). The website ran an unknown client, an unregistered redirect address, a
    code exchanged with a wrong verifier, a reused code and an unknown refresh token. At Warning and above,
    OpenIddict wrote only "An error occurred while trying to revoke the tokens associated with the authorization
    '<id>'" on the reused code: an internal authorization id and an EF Core exception, caused by the in-memory test
    database not supporting `ExecuteUpdate`, so PostgreSQL does not produce it. ASP.NET Core added
    `FailedToDeterminePort` (no HTTPS port in tests). The MCP server ran an expired token, a token without the
    needed scope and refused lookups: JwtBearer, ASP.NET Core and the MCP SDK wrote nothing at Warning or above
    (JwtBearer logs a failed validation at Information). No record carried a code, verifier, token, `state`, code
    challenge or full address, so the levels stay as they are.

### D5. Conventions for log statements

They apply to every statement this change touches, and change `add-application-logging` applies them to all.

- Source-generated log methods (`[LoggerMessage]`) only, never `logger.LogXxx("...")` at the call site and
  never string interpolation in a template. A class that logs declares its methods in a nested
  `private static partial class Log`, so the events sit next to the code that raises them. An event that several
  classes share, such as `PageActionFailed` for the pages (D7), is declared once in a static class of its own.
- Event ids are unique across the solution, in ranges per area:

  | Range | Area |
  |---|---|
  | 1000-1999 | startup and configuration |
  | 2000-2999 | accounts and sign-in |
  | 3000-3999 | flashcards |
  | 4000-4999 | AI generation and OpenRouter |
  | 5000-5999 | OAuth and connected apps |
  | 6000-6999 | MCP server |
  | 7000-7999 | pages (unexpected errors in the UI) |

- The event name is the method name (the generator's default), in PascalCase, saying what happened:
  `SignInRefused`, `FlashcardArchived`.
- Templates are in English and in the past tense, one sentence. Values are named in PascalCase, and the same
  name means the same thing in every event, so that one Grafana filter works across events: `{UserId}`,
  `{FlashcardId}`, `{JobId}`, `{ClientId}`, `{MaskedEmail}`, `{Reason}`, `{Count}`, `{ElapsedMs}`.
- Levels:
  - **Information:** a change of state or a decision (signed in, flashcard saved, token issued, generation
    completed).
  - **Warning:** an expected refusal, or a failure of something outside the application (wrong password,
    sign-in throttled, key rejected, OpenRouter unreachable, OAuth request refused).
  - **Error:** an unexpected exception, logged once, where it is handled.
  - **Critical:** the application cannot do its job (missing configuration at startup).
  - **Debug:** reads and details. Not written by default (D4).
- An exception is passed as the exception argument and never formatted into the message.
- A unit test reflects over the Fiszki assemblies and checks that every `[LoggerMessage]` event id and event
  name is unique. The analyzers CA1848 and CA2254 become warnings at the end of `add-application-logging`, once
  every statement follows the convention.

### D6. User identifiers and masking

- Allowed values: account id, flashcard, job and proposal ids, OAuth `client_id`, scope names, grant type,
  tool name, counts, durations, HTTP status codes, failure kinds, and the masked email address.
- Never: what the spec lists under "No credentials or user content in logs".
- `EmailMasker` gets a method for logs. It returns the leaderboard mask (`ja***@example.com`) for a well-formed
  address, and the constant `(not an email)` for any other value, so that a password typed into the email field
  never reaches a log, not even its first two characters (spec, "How users are identified in logs"). The
  leaderboard masking stays as it is.
- Only `Fiszki.Services` logs events that involve an email address, because the services know it: registration,
  sign-in, throttling, and the MCP lookup by email. The hosts log account ids and client ids. So the masking
  stays in one place and the architecture rule stays as it is.
- *Alternative: make the masker public for the hosts.* Rejected: every page would become a place where a raw
  address can slip into a log.
- *Alternative: log a hash of the address.* Rejected: it cannot be read, and the hash of a common address can be
  found by guessing.

### D7. Bringing today's statements in line

Based on an inventory of the current code (2026-12-22). Each statement this change touches follows D5; the
statements it does not touch are converted area by area in `add-application-logging`.

- **User content in log messages:**
  - `GenerationService.cs:80` (`{Topic}` is the full `SourceText`) logs the job id and the length of the
    source text instead. `OpenRouterFlashcardProposalGenerator.cs:105` (the same) logs the number of proposals
    and the length of the source text. It does not know the job.
  - `OpenRouterChatService.cs:377` (the whole AI response body) logs the schema name and the body's length.
  - `OpenRouterChatService.cs:387` (the raw OpenRouter error body) logs the status code, the correlation id and,
    when the body can be parsed, OpenRouter's error code. The error body can quote the prompt, for example in a
    moderation refusal.
- **User content in exception messages, which reach the logs with the exception:**
  - The `OpenRouter*Exception` messages built at `OpenRouterChatService.cs:393-418` embed the raw error body.
    `GenerationService.cs:121` logs them with the exception. The messages keep the status code and OpenRouter's
    error code only. No page shows these messages: the generation shows its own constant texts.
  - `ConflictException` at `UserService.cs:51` contains the email address. The new message names no address
    ("An account with this email address already exists."). The registration page shows it as it does today,
    and `UserServiceTests` follows.
  - FluentValidation's `ValidationException` carries the raw input in `Errors[].AttemptedValue` (passwords,
    addresses, card text, source text). No log statement may pass on or expand `Errors`. A validation failure is
    logged by its kind, without the exception.
  - Found during implementation: a `System.Text.Json` `JsonException`'s message quotes the input (`'…' is an
    invalid JSON literal`). For OpenRouter's answers that is AI content, and for the structured answer the generated
    flashcards. `OpenRouterChatService` therefore logs a JSON failure by its path, line and byte position, never
    with the exception, and the `OpenRouter*Exception` it throws carries neither the `JsonException` nor its message
    (`OpenRouterResponseUnreadable`, and `OpenRouterAnswerDoesNotMatchSchema` for the structured answer). The same
    holds for any later code that parses user or AI content.
- **`Console.WriteLine`:**
  - The debugging output of `Register.razor` (lines 72, 78, 84, 90, 129: the email address and the password
    lengths) is removed.
  - The startup output of `Program.cs` and the counts of `TestDataSeeder` become startup events (1000 range).
  - The exceptions printed by `Login.razor`, `ConnectedApps.razor`, `Account.razor`, `Flashcards.razor` and
    `GeneratePage.razor.cs` become one shared Error event, `PageActionFailed` (7000 range), with the page and
    the action as fields and the exception attached. It is declared once in the website's Components, not per
    page. The silent catch blocks that print nothing today are left to `add-application-logging`.
- **Levels:**
  - `GenerationService.Fail` logs a rejected key, missing credits, a refused request and a rate limit as
    Warning without a stack trace, and anything else as Error with the exception.
  - `OpenRouterChatService.cs:73-77` stops logging a cancelled request (the user leaves the page or cancels) as
    an Error.
- **Fine as they are, apart from the conversion in `add-application-logging`:** the logs of
  `UserOpenRouterKeyService`, `UserFlashcardsService`, `PreRegisteredClientsSeeder`, `AiGenerationStartup`, the
  MCP server's `Program.cs` and `FiszkiTools`. They carry ids, states and setting names only. The refusal log of
  `ClientMetadataDocumentResolver` is the one exception: it is converted here, because the export tests need an
  event with a name that a request can trigger.

### D8. Tests of what the exporter receives

- Website: a factory in the style of `TracingWebApplicationFactory`. It runs in the Test environment, sets
  `OTEL_EXPORTER_OTLP_LOGS_ENDPOINT` to a closed port and adds the in-memory exporter to the logging provider.
  Tests: a record carries the service name, the environment, the rendered message, its values as fields and its
  event name; a record written inside a traced request carries its trace id (with the trace endpoint set too);
  without the logs endpoint nothing is captured; in the Production environment with `TestMode=true` and the logs
  endpoint, records are captured while no span is recorded and `/metrics` answers 404.
- Privacy: one test runs the flows that handle secrets and content with distinctive values: a sign-in (password
  and email address), a sign-in with a non-address in the email field, a registration, an OAuth authorization
  request (`state`, `code_challenge`), saving an own OpenRouter key, and a generation with the fake model
  (source text). It checks that no captured record contains any of these values, or a full email address,
  anywhere: message, attributes, exception message or stack trace. The same in the MCP server: the bearer
  token, and the email address given to `get_user_flashcards`.
- Unit tests with `FakeLogger` (`Microsoft.Extensions.Diagnostics.Testing`, new in `Fiszki.Tests`): the
  OpenRouter error body and an unreadable body are not in any record, the generation source text is not in any
  record, and the cases of the masking method.
- The event uniqueness test (D5).

### D9. Loki in the local stack

- `monitoring/compose.yaml` adds `grafana/loki` with a pinned version, as a single binary with filesystem
  storage in a named volume and a 7-day retention (compactor retention on), like Prometheus and Tempo.
  `auth_enabled: false`. Port 3100 is published on `127.0.0.1` only, for OTLP ingestion under `/otlp`.
- Labels: Loki's default OTLP mapping turns `service.name` (`service_name`) and the environment into index
  labels. Record attributes become structured metadata, so per-record values such as ids never become labels.
- Grafana: a Loki data source (uid `loki`) with a derived field from the record's trace id to the Tempo data
  source, and on the Tempo data source a trace-to-logs link to Loki, filtered by trace id and service name.
  Grafana's Logs view (Logs Drilldown) works on the Loki data source; this is checked with live output.
- The Fiszki dashboard gets a "Logs" row with the log volume by level and a panel of the most recent records,
  both for the selected application.

### D10. The destination of the deployed applications

- Grafana Cloud's OTLP endpoint. Each deployed application gets `OTEL_EXPORTER_OTLP_LOGS_ENDPOINT` and
  `OTEL_EXPORTER_OTLP_LOGS_HEADERS` (the credentials) in its settings, by hand after the merge. Their values never
  enter the repository, the README or the wiki.
- Both hosts are configured the same way. The logs are viewed in Grafana Cloud's own Grafana (Explore and the
  Logs view). The local dashboard is not deployed there.
- The headers setting is URL-decoded: `Authorization=Basic%20<credentials>` reaches the destination as the header
  `Authorization: Basic <credentials>` (checked against a raw OTLP export during implementation).
- *Alternative: set them from the CI/CD workflow with repository secrets.* Rejected for now: they are set once,
  and leaving them out keeps the pipeline unchanged.

### D11. Documentation

- `README.md`, "Local Monitoring": logs in the stack, the Logs view, moving between a trace and its logs, and
  exporting the logs endpoint when starting the website in test mode without `test-mode.sh`.
- A short paragraph on the deployed applications' logs: that they go to Grafana Cloud and which setting names
  switch it on, with no values.
- "Security & Privacy": the "Audit Trail: User action logging" claim is replaced by what is true: diagnostic
  logs that identify users only by account id and masked email address, and never contain credentials or
  content.

## Risks / Trade-offs

- [Account ids and masked email addresses are stored by a third party] → User decision (2026-12-22). Minimal
  identifiers (D6), no credentials or content (spec, tests), and the destination keeps logs only for a limited
  time.
- [A framework or library writes a credential at Warning or above] → A task checks what OpenIddict and the MCP
  SDK write. The privacy tests run the real flows and check the exported records.
- [An exception message built from user input reaches the logs with the exception] → The known cases are
  fixed (D7). New exceptions follow the same rule: no user input in messages. The privacy tests check exception
  messages and stack traces of the captured records.
- [A page reads the user's name claim for a log] → The website's `Name` claim and the OAuth cookie's `Name`
  claim hold the email address. Logs use the `NameIdentifier` claim (the account id) only (D6).
- [The exporter does not send event ids and names by default] → Checked against live output; the setting from D3
  turns them on.
- [The credentials header for Grafana Cloud needs a particular encoding (the space in `Basic ...`)] → Checked
  once against Grafana Cloud before the settings are kept.
- [The destination cannot be reached or refuses logs, for example over a quota] → The batched background export
  drops what it cannot send, and the application is unaffected (spec, "Applications keep working without the
  stack").
- [Logs are lost when a process crashes] → Accepted. A normal shutdown flushes the batch.
- [The Development console loses EF Core's database commands] → They are in the traces (D4).
- [Loki label cardinality] → Only resource attributes become labels (D9).
- [The same failure is logged twice, where it is caught and where it is rethrown] → Logged once, where it is
  handled (D5).

## Migration Plan

1. Merge, in one pull request with `add-application-logging`. The deployed applications behave as before: no
   logs endpoint is configured yet, so nothing is sent.
2. Create write credentials for logs in Grafana Cloud, set the two settings on each deployed application and
   restart it. Check that its logs arrive in Grafana Cloud.
3. Rollback: remove the settings (export stops at the next restart, no new deployment needed), or revert the
   change.

## Open Questions

- Whether the deployed website keeps the monitoring configured for it outside the repository. The README line
  about production monitoring follows that decision. The specs and tasks do not depend on it.
