---
title: Local observability (metrics, traces, logs and the monitoring stack)
type: architecture
summary: How the website and the MCP server collect metrics and traces with OpenTelemetry for local development and test runs only (the /metrics endpoint, the OTLP endpoint switch, the http-telemetry launch profile, test-mode.sh), what the metrics and spans contain and leave out, and the local Prometheus, Tempo, Loki and Grafana stack in monitoring/ with its Fiszki dashboard, the Logs view and the links between traces and logs.
tags: [observability, telemetry, opentelemetry, otel, sqlclient, database-spans, metrics, prometheus, traces, tracing, spans, tempo, grafana, dashboard, monitoring, local-monitoring, otlp, logs, loki, logs-view, logs-drilldown, trace-to-logs, metrics-endpoint, scrape, blazor-circuits, signalr, http-telemetry, launch-profile, test-mode, browser-tests, traffic, docker, podman, compose]
sources:
  - Observability/TelemetrySetup.cs
  - Fiszki.McpServer/Observability/TelemetrySetup.cs
  - Program.cs
  - Fiszki.McpServer/Program.cs
  - Properties/launchSettings.json
  - Fiszki.McpServer/Properties/launchSettings.json
  - test-mode.sh
  - Fiszki.csproj
  - Fiszki.McpServer/Fiszki.McpServer.csproj
  - monitoring/compose.yaml
  - monitoring/prometheus/prometheus.yml
  - monitoring/tempo/tempo.yaml
  - monitoring/loki/loki.yaml
  - monitoring/grafana/provisioning/datasources/datasources.yaml
  - monitoring/grafana/provisioning/dashboards/dashboards.yaml
  - monitoring/grafana/dashboards/fiszki.json
  - Fiszki.Tests/Integration/Observability/MetricsEndpointTests.cs
  - Fiszki.Tests/Integration/Observability/TracingTests.cs
  - Fiszki.McpServer.Tests/ObservabilityTests.cs
  - openspec/specs/observability/spec.md
  - openspec/changes/archive/2026-12-22-add-local-observability/design.md
  - README.md
  - Fiszki.Tests/Integration/Observability/AccountTracingTests.cs
  - Observability/LogEventNameProcessor.cs
  - Fiszki.Tests/Integration/Observability/LoggingTests.cs
  - openspec/changes/archive/2026-12-23-add-log-export/design.md
verified_commit: 1fa125982ec830e9b3ba99bb9ad0665f4e79101a
confidence: high
---

# Local observability (metrics, traces, logs and the monitoring stack)

## Responsibility

Lets a developer see the traffic the website and the MCP server handle while they run **locally**,
a browser test run included: request rates and durations, Blazor circuits and UI events, outgoing
calls, the .NET runtime, and one trace per request or click. It comes from change
`add-local-observability` (`openspec/specs/observability/spec.md`).

It is **not** monitoring of the deployed applications: outside the Development and Test environments
the applications collect nothing, serve no `/metrics` and send no traces (requirements "No metrics
outside the Development and Test environments" and "No traces outside the Development and Test
environments"). **Logs are the exception**: both applications send their logs wherever a logs endpoint is
configured, the deployed applications included (to Grafana Cloud), and locally to Loki in this stack; what a
log may contain and which events exist is in [[application-logging]] (change `add-log-export`, archived on
2026-12-23). There are no custom business metrics.

```
 website / MCP server (on the host)                    monitoring/ (containers, 127.0.0.1 only)
 +-------------------------------+   GET /metrics     +------------+
 | OpenTelemetry meters          |<-------------------| Prometheus |  every 5 s, 7 days
 | (Development and Test only)   |                    +-----+------+
 |                               |   OTLP gRPC :4317  +-----+------+
 | OpenTelemetry tracing         |------------------->|   Tempo    |  7 days
 | (Development and Test, and    |                    +-----+------+
 |  only with an OTLP endpoint)  |   OTLP HTTP :3100  +-----+------+
 | OpenTelemetry logs (any       |------------------->|    Loki    |  7 days
 |  environment, only with a     |                    +-----+------+
 |  logs endpoint)               |                          |
 +-------------------------------+                    +-----v------+
                                                      |  Grafana   |  :3000, no sign-in
                                                      +------------+
```

## Rules

- **Metrics only in Development and Test.** Both applications serve their metrics at `/metrics` in
  the Prometheus text format, to anyone, without a token, only in the `Development` or `Test`
  environment, decided by the environment name and **not** by test mode: the website with
  `TestMode=true` in another environment still answers 404 (requirements "Metrics endpoint in the
  Development and Test environments" and "No metrics outside the Development and Test environments";
  `Fiszki.Tests/Integration/Observability/MetricsEndpointTests.cs` `InTheTestEnvironment_MetricsAreServedAsPrometheusText`,
  `InTheDevelopmentEnvironment_MetricsAreServed`, `InProduction_MetricsAreNotServed`,
  `InProductionWithTheTestDatabase_MetricsAreNotServed`; `Fiszki.McpServer.Tests/ObservabilityTests.cs`
  `WithoutAToken_MetricsAreServedAsPrometheusText`, `InProduction_MetricsAreNotServedAndNothingIsTraced`).
  On the MCP server `/mcp` still needs a token (`TheMcpEndpoint_StillRequiresAToken`).
- **Traces need an OTLP endpoint as well.** Tracing is registered only in Development or Test **and**
  when the setting `OTEL_EXPORTER_OTLP_ENDPOINT` is not empty. Only the `http-telemetry` launch profiles
  and `test-mode.sh` set it; the default `http` profile, the `appsettings` files, CI and the in-process
  tests do not (requirements "Traces in the Development and Test environments" and "No traces outside
  the Development and Test environments"; `Fiszki.Tests/Integration/Observability/TracingTests.cs`
  `WithoutAnOtlpEndpointOrOutsideDevelopmentAndTest_NothingIsTraced`,
  `WithAnOtlpEndpointInDevelopment_ATracerProviderIsRegistered`).
- **Collecting is not traffic.** Requests to `/metrics` are left out of the HTTP request metrics and
  produce no trace (requirement "Collecting metrics is not counted as traffic";
  `Fiszki.Tests/Integration/Observability/MetricsEndpointTests.cs` `CollectingMetrics_IsNotCountedAsHttpTraffic`,
  `Fiszki.Tests/Integration/Observability/TracingTests.cs` `CollectingMetrics_IsNotTraced`). The routing
  meter still counts its route matches (`aspnetcore_routing_match_attempts_total`), which is not request
  traffic (design D4 of the archived change).
- **No user data in metrics, no credentials in spans.** Requests are labelled with their route template,
  not the concrete path; query string values are redacted in spans (`url.query` keeps the keys, every value
  becomes `Redacted`); headers, bodies and SQL parameter values are never recorded, so no password, access
  token, authorization code or PKCE value appears (requirements "No user data in metrics" and "No
  credentials in traces"; `Fiszki.Tests/Integration/Observability/MetricsEndpointTests.cs`
  `OAuthQueryValues_DoNotAppearInTheMetrics`, `Fiszki.Tests/Integration/Observability/TracingTests.cs`
  `OAuthQueryValuesAndPasswords_DoNotAppearInAnySpan`, `Fiszki.McpServer.Tests/ObservabilityTests.cs`
  `AToolCall_IsTracedWithItsMethodAndToolName_AndNoSpanCarriesTheToken`). The database spans carry the
  SQL text with parameter placeholders (`@userId`, `?`), `db.system.name`, `db.namespace` and
  `db.query.summary`, never parameter values. The stable SqlClient instrumentation cannot record them at all (its
  `SetDbQueryParameters` option is not public). This was observed in a live trace of registering, creating a
  flashcard and opening the list, which held no password, email address or flashcard text (archived change
  `move-database-to-azure-sql`, task 5.1). Until that change the spans came from Npgsql and carried the
  connection's host, port, database and user name, never its password.
- **Logs need the logs endpoint.** The logging provider exports over OTLP only when
  `OTEL_EXPORTER_OTLP_LOGS_ENDPOINT` holds an address, in any environment; the `http-telemetry` profiles and
  `test-mode.sh` point it to Loki (`http://localhost:3100/otlp/v1/logs`). Rules and events: [[application-logging]]
  (requirement "Logs sent to a configured log destination").
- **The applications keep working without the stack.** Traces and logs are exported in batches in the
  background; what cannot be sent is dropped, so no request fails or waits (requirement "Applications keep
  working without the stack"; checked by hand with browser tests while the stack was down, task 6.3 of the
  change, and again for logs with both endpoints on a closed port, task 5.4 of `add-log-export`).

## Structure

- **Website:** `Observability/TelemetrySetup.cs` (namespace `Fiszki.Observability`).
  `AddFiszkiTelemetry` registers OpenTelemetry with the service name `fiszki-website` when `IsEnabled`
  holds, tracing when `IsTracingEnabled` holds, and log export when `IsLogExportEnabled` holds (with
  `Observability/LogEventNameProcessor.cs` `LogEventNameProcessor` in front of the exporter); the resource also
  carries `deployment.environment.name`. `MapFiszkiMetrics` maps `/metrics` with `DisableHttpMetrics()`.
  `Program.cs` calls both, the second right after the OAuth endpoints.
- **MCP server:** `Fiszki.McpServer/Observability/TelemetrySetup.cs`, the same shape with the service
  name `fiszki-mcp-server`; `/metrics` is mapped without `RequireAuthorization`.
- **One copy per host on purpose.** The hosts share only `Fiszki.Services` and `Fiszki.Database`, and
  `Fiszki.Services` may not depend on ASP.NET Core, where the scraping endpoint comes from; the setup is
  therefore duplicated instead of shared (design D8; see [[application-layers]]).

### What is measured (metrics)

| Area | Source | Examples in Prometheus |
|---|---|---|
| Incoming HTTP, Kestrel, routing, rate limiting, authentication | `AddAspNetCoreInstrumentation()` (on .NET 10 it enables every built-in ASP.NET Core meter) | `http_server_request_duration_seconds` by `http_route` and status, `kestrel_active_connections` |
| Blazor (website) | the same, plus `Observability/TelemetrySetup.cs` `BlazorCircuitsMeter` named explicitly | `aspnetcore_components_circuit_active`, `aspnetcore_components_circuit_connected`, `aspnetcore_components_circuit_duration_seconds`, `aspnetcore_components_handle_event_duration_seconds` (handled UI events) |
| SignalR (website) | the same | `signalr_server_active_connections` |
| Outgoing calls | `AddHttpClientInstrumentation()` | `http_client_request_duration_seconds` by `server_address` (OpenRouter, client metadata documents, and the OTLP export itself on port 4317) |
| MCP operations (MCP server) | `Fiszki.McpServer/Observability/TelemetrySetup.cs` `McpSdkTelemetry` (`Experimental.ModelContextProtocol`) | `mcp_server_operation_duration_seconds` by `mcp_method_name` only; the tool name is not on the metric (`AfterAToolCall_TheMcpOperationDurationIsServed`) |
| .NET runtime | `Observability/TelemetrySetup.cs` `RuntimeMeter` (`System.Runtime`) | memory working set, GC collections and heap, thread pool, CPU time |

### What a trace shows (spans)

- **Incoming HTTP requests**, named by method and route (`GET /login`;
  `Fiszki.Tests/Integration/Observability/TracingTests.cs` `APageRequest_IsTracedAsAServerSpanNamedByItsRoute`).
  The Blazor WebSocket request stays one long span for the life of the connection.
- **Blazor** (`Observability/TelemetrySetup.cs` `BlazorSources`): circuit start (`Circuit ...`),
  navigation (`Route /login -> Fiszki.Components.Pages.Login`) and **one trace per handled UI event**
  (`Event onclick -> ...`), linked to the circuit and HTTP activities instead of nested in the WebSocket
  request.
- **Outgoing `HttpClient` calls**, as children of the request or event that made them, with the
  destination host.
- **Database commands** from the OpenTelemetry SqlClient instrumentation (`AddSqlClientInstrumentation` in
  `Observability/TelemetrySetup.cs` `AddFiszkiTelemetry` and in `Fiszki.McpServer/Observability/TelemetrySetup.cs`
  `AddFiszkiTelemetry`), as children of the request or event. For example, "Route /flashcards" has
  `SELECT [flashcards]` and `SELECT [users]` spans, and "onclick Register.HandleRegister" has `SELECT` and
  `INSERT [users]` (observed against the local SQL Server, archived change `move-database-to-azure-sql`, task 5.1).
  Test mode uses the in-memory database, so browser test runs show no SQL spans ([[database]]).
- **MCP requests** (`Fiszki.McpServer/Observability/TelemetrySetup.cs` `McpSdkTelemetry`) with
  `mcp.method.name` and, for a tool call, `gen_ai.tool.name`.

The spec also expects an OpenRouter call to sit under the click that generated flashcards (requirement
"What a trace shows", scenario "Click that calls OpenRouter"). This was **not observed directly**, because
no OpenRouter key was available when the change was checked; the same nesting was observed for SQL spans
under a click and for an outgoing call under a request. Since 2026-12-22 a local browser test run started
with `test-mode.sh` without `OPENROUTER_API_KEY` uses the fake AI model and makes no OpenRouter call at all
(see [[ai-generation-availability]]), so such a run shows no OpenRouter span or client metric; the key check
of a saved own key (`GET key`) is an outgoing call like any other.
Two integration tests check that saving an own OpenRouter key and changing a password leave neither secret in
any span (`Fiszki.Tests/Integration/Observability/AccountTracingTests.cs` `SavingAKey_LeavesItInNoSpan`,
`ChangingThePassword_LeavesNeitherPasswordInAnySpan`).

## Interactions

- **Who collects:** Prometheus in the local stack pulls `/metrics`; Tempo receives the traces over OTLP;
  Grafana reads both. Nothing outside the developer machine is involved.
- **Browser tests:** `test-mode.sh` exports `OTEL_EXPORTER_OTLP_ENDPOINT=http://localhost:4317` and
  `OTEL_EXPORTER_OTLP_LOGS_ENDPOINT=http://localhost:3100/otlp/v1/logs` (unless they are already set) before
  starting the website in test mode on port 5000, so a local browser test run sends traces and logs. CI starts the website itself and never sets the endpoint, so CI collects metrics in
  memory (nobody scrapes them) and records no traces; see [[ci-cd-and-startup]].
- **MCP hosts:** traffic of a real host such as Claude Code or VS Code shows up under `fiszki-mcp-server`
  when the MCP server runs with its `http-telemetry` profile; its in-process tests send nothing; see
  [[mcp-server]].

## Configuration and wiring

- **Launch profiles.** `Properties/launchSettings.json` and `Fiszki.McpServer/Properties/launchSettings.json`
  have `http-telemetry` after `http`: the same port and environment plus the OTLP endpoint and the logs
  endpoint. `dotnet run` without `--launch-profile` uses the first profile, `http`, which serves metrics but
  sends no traces or logs.
- **Packages.** OpenTelemetry 1.22.0 (hosting, ASP.NET Core and `HttpClient` instrumentation, OTLP
  exporter) and the prerelease Prometheus exporter for ASP.NET Core pinned to `1.22.0-beta.1`, in
  `Fiszki.csproj` and `Fiszki.McpServer/Fiszki.McpServer.csproj` (design D9).
- **The stack** (`monitoring/compose.yaml`, started with `docker compose` or `podman compose`):
  - Prometheus v3.17.0 (`monitoring/prometheus/prometheus.yml`): jobs `fiszki-website-development`
    (port 5290), `fiszki-website-test` (5000) and `fiszki-mcp-server` (5300) at `host.docker.internal`,
    every 5 seconds, 7-day retention, with the start-timestamp feature so the first value of a new counter
    series is counted when the selected range covers the application's start.
  - Tempo 3.1.2 as a single binary (`monitoring/tempo/tempo.yaml`): OTLP on 4317 (gRPC) and 4318 (HTTP),
    local storage, 7-day retention.
  - Loki 3.7.11 as a single binary (`monitoring/loki/loki.yaml`): OTLP over HTTP under `/otlp` on port 3100,
    filesystem storage, 7-day retention. Index labels are `service_name`, `deployment_environment_name` and
    `service_instance_id`; every other value of a record (event name, account id, trace id) is structured
    metadata, filtered with `| event_name="..."`.
  - Grafana 13.4.1: anonymous access as Admin with the login form off; Prometheus, Tempo and Loki data sources
    (`monitoring/grafana/provisioning/datasources/datasources.yaml`) and the provisioned **Fiszki** dashboard
    (`monitoring/grafana/dashboards/fiszki.json`), which is also the home page. A log record's `trace_id` opens
    its trace (a derived field of the Loki data source), and a span offers the logs of its trace (the Tempo
    data source's trace-to-logs query). The Logs view (Drilldown -> Logs, the Logs Drilldown app) lists both
    applications by level.
  - Every port is published on `127.0.0.1` only. The folder is excluded from the website's build output
    (`Fiszki.csproj` `DefaultItemExcludes`). It is called `monitoring/`, not `observability/`, because on
    case-insensitive file systems that would be the website's `Observability/` code folder (design D10).
- **The Fiszki dashboard** (requirement "Dashboard shows the traffic of a test run"): an application
  selector; totals for the selected range (HTTP requests, UI events handled, circuits closed, outgoing
  calls, errors); request rate and p95 duration by route, with route-less requests (static files, 404s)
  named as such; error responses; Kestrel and WebSocket connections; circuits, SignalR connections and UI
  events per second; outgoing calls and their p95 by host without the OTLP export; MCP operations by
  method; memory, CPU, GC and thread pool; and a table of the newest traces without the
  `ComponentHub/OnRenderCompleted` render acknowledgements. New traces appear after about half a minute. A
  *Logs* row at the bottom shows the selected application's log volume by level and its latest records.
- **How to run it:** `README.md`, section "Local Monitoring (metrics, traces and logs)".

## Behavior worth knowing

- **The browser tests' website runs in the Development environment.** `test-mode.sh` and the CI job pass
  `--environment Test` to `dotnet run`, but the .NET 10 SDK takes `-e|--environment` as its own option for
  setting an environment variable, and `dotnet run` applies the first launch profile, which sets
  `ASPNETCORE_ENVIRONMENT=Development`; test mode comes from `--test-mode` or `TestMode=true` (observed when
  the change was implemented; design Context of the archived change). That is why the OTLP endpoint is not
  in `appsettings.Development.json`: CI loads that file too. See [[ci-cd-and-startup]].
- **macOS AirPlay on port 5000.** The AirPlay Receiver listens on `*:5000`. If Prometheus scrapes that
  port before the test-mode website listens there, it keeps a keep-alive connection to AirPlay and the
  target stays down (HTTP 403) until Prometheus restarts; `test-mode.sh`'s readiness check can be fooled
  the same way. `README.md` gives the workaround.
- **Grafana and an edited dashboard file.** Grafana does not always notice an edited
  `monitoring/grafana/dashboards/fiszki.json` on the bind mount; restarting the `grafana` service reloads it.
  The same holds for the data source file.
- **Port 5000 can be taken entirely.** On 2026-12-23 a macOS machine with the AirPlay Receiver on would not let
  the test-mode website bind `127.0.0.1:5000` at all ("address already in use"); the checks of `add-log-export`
  and `add-application-logging` therefore ran test mode on another port with `FISZKI_BASE_URL` for the browser
  tests. Without `--urls`, Kestrel's default is port 5000 too; `--test-mode` must come after `--urls`, or the
  command line reads `--urls` as the value of `--test-mode`.

## Related

- [[database]]
- [[application-layers]]
- [[mcp-server]]
- [[ci-cd-and-startup]]
- [[information-pages]]
- [[authentication-session]]
- [[application-logging]]
