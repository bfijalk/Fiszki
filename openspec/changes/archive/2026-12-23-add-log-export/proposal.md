# Proposal

## Why

The Logs view of the local Grafana is empty: the website and the MCP server write their logs only to the
console, and the local monitoring stack has no log store. The deployed applications' logs cannot be searched in
Grafana either. Before logs are sent anywhere, some of today's log statements must change, because they write
what must never leave the application: the full source text of a generation, the body of an OpenRouter
response, and, from the registration page, every email address typed into the form.

## What Changes

- Both applications send their logs over OTLP whenever an OTLP logs endpoint is configured, in any
  environment, production included. Without one they send nothing, and their console output stays as it is.
- Locally, the `http-telemetry` launch profiles and `test-mode.sh` point the logs endpoint to the local stack.
  The default launch profile, the `appsettings` files, the CI pipeline and the integration tests do not.
- The deployed applications send their logs to Grafana Cloud. Its endpoint and credentials are set in the
  deployed applications' settings, outside the repository. Metrics and traces stay in the Development and Test
  environments only, as today.
- Each sent record carries the service name, the environment, the level, the component that wrote it, its
  event name, the rendered message, each structured value as its own field, the trace and span ids when it was
  written inside a traced request or event, and the exception when there is one.
- The applications send their own logs from the Information level up and the logs of the frameworks and
  libraries they use only from the Warning level up.
- Content rules for every log statement, sent or written to the console: no credentials and no user content.
  A user is identified only by their account id and their masked email address (as on the leaderboard), and a
  value typed as an email address that is not one is never logged.
- Today's log statements are brought in line with these rules: the generation source text and the OpenRouter
  response and error bodies leave the logs, the debugging output of the registration page is removed,
  `Console.WriteLine` gives way to the logging API, and expected failures of a generation are logged as
  warnings rather than errors.
- Conventions for writing log statements (source-generated log methods, stable event names, event id ranges
  per area) are set in design.md and used for every statement this change touches. The change
  `add-application-logging` applies them to every area of both applications.
- The local monitoring stack gets Loki as its log store. Grafana gets it as a data source, links between a
  trace and its logs in both directions, and a logs panel on the Fiszki dashboard, so its Logs view shows both
  applications.
- `README.md`: the local monitoring section covers logs, a short note names where the deployed applications'
  logs go, and the "Audit Trail" claim is corrected.
- Unchanged: metrics and traces (Development and Test only), the CI pipeline, the console log format. Out of
  scope: the log events of each area (change `add-application-logging`), metrics and traces of the deployed
  applications, alerting, and the Fiszki dashboard in Grafana Cloud.

## Capabilities

### New Capabilities
_None._

### Modified Capabilities
- `observability`: adds where the logs go and in which environments, what a sent record carries, which logs
  are sent, and the rules on credentials, user content and user identifiers in logs; extends the local stack,
  Grafana, the dashboard and "Applications keep working without the stack" to logs.

## Impact

- Code: both `TelemetrySetup` classes register the OpenTelemetry logging provider. `Program.cs` of both hosts,
  `TestDataSeeder` and the pages that print with `Console.WriteLine` (Register, Login, Account, Connected Apps,
  Flashcards, Generate) use the logging API instead. `GenerationService`, `OpenRouterChatService` and
  `OpenRouterFlashcardProposalGenerator` stop logging user content. `EmailMasker` gets the masking used in logs.
- Configuration: `appsettings.json` of both hosts sets the levels sent over OTLP. The `http-telemetry`
  launch profiles and `test-mode.sh` get the local logs endpoint. The deployed applications get the logs
  endpoint and credentials by hand after the merge.
- Dependencies: no new package in the hosts; the OpenTelemetry packages are already there. `Fiszki.Tests`
  gets `Microsoft.Extensions.Diagnostics.Testing` for `FakeLogger`.
- New files: the Loki configuration in `monitoring/`. The compose file, the Grafana data sources and the
  dashboard JSON change.
- Tests: integration tests in both hosts for when logs are sent, what a record carries and what it must never
  contain; unit tests for the masking and for the OpenRouter bodies. The architecture tests stay unchanged and
  must keep passing.
- Documentation: `README.md`. Wiki pages are refreshed by the wiki ingest when the change is archived.
