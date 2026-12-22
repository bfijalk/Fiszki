# Design

## Context

See proposal.md for why. The current state that shapes the approach:

- Two hosts, both on .NET 10: the website (`Program.cs`: Blazor Server, the OAuth authorization server,
  OpenRouter calls through a typed `HttpClient`) and the MCP server (`Fiszki.McpServer/Program.cs`). Neither
  has any telemetry code today.
- Each host already decides some behavior by environment at startup: the website computes `isTestMode`
  (Test environment, the `TestMode` setting or `--test-mode`), and the MCP server uses
  `IsDevelopment() || IsEnvironment("Test")` to allow plain-HTTP metadata.
- The browser tests run against the website in test mode on `http://localhost:5000`, started by `test-mode.sh`
  (`--test-mode`) or, in CI, with `TestMode=true`. Both start it with `dotnet run`, which applies the first
  launch profile (`http`, `ASPNETCORE_ENVIRONMENT=Development`). Their `--environment Test` does not reach the
  application: `dotnet run` 10 takes `-e|--environment` as its own option for setting an environment variable.
  So both run in the **Development** environment, and CI loads `appsettings.Development.json` (checked during
  implementation on 2026-12-22; a quirk that predates this change and that it does not fix). Only the
  in-process integration tests run in the Test environment. Local development uses the `http` profile
  (`http://localhost:5290`); the MCP server listens on `http://localhost:5300` and is not started in CI.
- Telemetry the platform already emits on .NET 10 (no code needed to produce it, only to subscribe):
  - Blazor: the activity sources `Microsoft.AspNetCore.Components` (navigation and event handling, one
    activity per handled event, linked to the circuit and HTTP activities rather than nested in the
    long-lived WebSocket request) and `Microsoft.AspNetCore.Components.Server.Circuits` (circuit start), and
    the meter `Microsoft.AspNetCore.Components.Server.Circuits`. Activity names differ between Microsoft's
    documentation pages, so they are checked against live output.
  - PostgreSQL: Npgsql emits activities from the source `Npgsql`, with the SQL text and parameter
    placeholders, not parameter values.
  - MCP SDK (`ModelContextProtocol.Core` 2.4.0, read from the assembly): telemetry under the name
    `Experimental.ModelContextProtocol`, used for both its `ActivitySource` and its `Meter` (confirmed by
    reflection on `ModelContextProtocol.Diagnostics` during implementation, task 4.1), with the instruments `mcp.server.operation.duration` and
    `mcp.server.session.duration` and the span attributes `mcp.method.name`, `gen_ai.tool.name` and
    `mcp.session.id`.
- Architecture tests (`Fiszki.ArchitectureTests/LayerTests.cs`): the two hosts must not depend on each other
  and share only `Fiszki.Services` and `Fiszki.Database`; `Fiszki.Services` must not depend on ASP.NET Core;
  namespaces must be free of cycles.
- Middleware that could get in the way of `/metrics`: the website's OAuth middleware acts only on `/connect`
  and `/oauth`, its rate limiter has only a named policy for the authorization endpoint, and
  `UseHttpsRedirection` redirects only when an HTTPS port is configured (not in the `http` profile or in test
  mode). On the MCP server, `ScopeCheckMiddleware` acts only on `POST /mcp`, and only `/mcp` requires
  authorization.
- `Fiszki.csproj` sits at the repository root, so the Web SDK picks up every `*.json` below it as content
  unless the folder is listed in `DefaultItemExcludes`.
- Monitoring of the deployed applications is outside this change: nothing here may change what they do or send.

## Goals / Non-Goals

**Goals:**
- Make the traffic of a local test run visible, Blazor circuits included, with one command to start the
  monitoring stack and no manual Grafana setup.
- Show what one interaction did: for a click or a request, the queries and outgoing calls it caused and how
  long each took.
- Leave the deployed applications and the CI pipeline exactly as they behave today.

**Non-Goals:**
- Log export.
- Custom business metrics or spans in `Fiszki.Services` (generated flashcards, OpenRouter tokens).
- Linking a trace to the browser test that caused it (propagating trace context from the tests).
- Metrics derived from spans (Tempo's metrics generator, service graphs) and exemplars linking metric points
  to traces.
- Alerting, long-term retention, or running the stack anywhere but a developer machine.
- Collecting telemetry in CI or attaching it to test results.

## Decisions

### D1. Metrics: OpenTelemetry SDK with the Prometheus exporter, pulled by Prometheus

Each host registers the OpenTelemetry meter provider and maps the Prometheus scraping endpoint at `/metrics`
(`OpenTelemetry.Exporter.Prometheus.AspNetCore`). Prometheus pulls from it.

- *Alternative: push metrics over OTLP too.* Rejected: no `/metrics` endpoint in the application, which was
  the requested way to look at the numbers.
- *Alternative: the `prometheus-net` library.* Rejected: the request is OpenTelemetry, and the built-in .NET
  meters (HTTP, Kestrel, Blazor, SignalR, runtime) reach Prometheus through the OpenTelemetry SDK without
  extra code.

### D2. Metrics on only in the Development and Test environments, decided by environment name

Both hosts enable metrics when `IsDevelopment() || IsEnvironment("Test")`. When disabled, no meter provider is
registered and `/metrics` is not mapped, so the request falls through to the normal 404.

- The website deliberately does not use `isTestMode` here: `TestMode` or `--test-mode` can switch on the
  in-memory database in any environment, and telemetry must stay off outside Development and Test (spec
  scenario "Test database outside the Test environment"). This also makes the "off" case testable in process:
  Production with `TestMode=true` starts without PostgreSQL.
- *Alternative: a configuration flag (for example `Observability:ExposeMetrics`).* Rejected: one more setting
  to keep in step across two hosts and their appsettings files, for no case the environment name does not
  already cover. It mirrors the MCP server's existing environment check.
- *Alternative: always collect, map `/metrics` only locally.* Rejected: collection in production would serve
  no one and could interfere with the monitoring of the deployed applications.
- Consequence: the CI `functional-tests` job runs the website in the Development environment (see Context),
  so metrics are collected there too, in memory, with nobody scraping. This is accepted; the overhead is small.

### D3. Which meters

- `AddAspNetCoreInstrumentation()`: incoming HTTP requests and the other ASP.NET Core meters it enables
  (Kestrel connections, SignalR connections, routing, rate limiting).
- `AddHttpClientInstrumentation()`: outgoing calls, labelled with the destination host (OpenRouter, OAuth
  client metadata documents).
- `AddMeter("System.Runtime")`: the runtime meter built into .NET 9 and later (memory, GC, thread pool, CPU
  time). No runtime instrumentation package needed.
- Website only: `AddMeter("Microsoft.AspNetCore.Components.Server.Circuits")` (active, connected, duration).
  Found during implementation: on .NET 10, `AddAspNetCoreInstrumentation()` 1.22.0 already enables every
  built-in ASP.NET Core meter, SignalR (`Microsoft.AspNetCore.Http.Connections`) and Blazor included, so no
  SignalR meter is added by hand; the circuits meter is still named explicitly because the spec depends on it,
  and naming a meter twice is harmless.
- MCP server only: `AddMeter("Experimental.ModelContextProtocol")` (MCP operation and session durations).
- Resource attribute `service.name`: `fiszki-website` and `fiszki-mcp-server`, shared by metrics and traces.

Meter and instrument names are checked against a live `/metrics` during implementation.

### D4. Collection requests excluded from metrics and traces

The mapped endpoint gets `.DisableHttpMetrics()` (ASP.NET Core 9 and later), and the ASP.NET Core tracing
instrumentation gets a filter that drops requests to `/metrics`. A scrape every few seconds from three
targets therefore shows up neither as application traffic nor as a stream of tiny traces.

Checked during implementation: `DisableHttpMetrics()` keeps `/metrics` out of the `http_server_*` series;
the routing meter's `aspnetcore_routing_match_attempts_total` still counts its route matches, which is not
request traffic and is left as is.

- *Alternative: filter `route="/metrics"` out in every dashboard query and trace search.* Rejected: the raw
  output would still contain it, and every new panel or search would need the filter.

### D5. Traces: OTLP push straight to Tempo

Each host registers the OpenTelemetry tracer provider with the OTLP exporter
(`OpenTelemetry.Exporter.OpenTelemetryProtocol`), which reads the standard `OTEL_EXPORTER_OTLP_ENDPOINT`
setting. The applications send directly to Tempo in the local stack; Grafana reads Tempo.

- Traces cannot be pulled like metrics: every OpenTelemetry trace backend receives them pushed.
- *Alternative: Jaeger.* It has its own UI; Grafana can read it too. Rejected: Tempo is Grafana's native trace
  store, searchable with TraceQL from the same Grafana, which is where the user looks.
- *Alternative: an OpenTelemetry Collector between the applications and Tempo.* Rejected for now: there is
  nothing to process or fan out, so it would be one more container and config file with no effect. It becomes
  useful if logs are added later.
- *Alternative: replace the stack with the all-in-one `grafana/otel-lgtm` container.* Rejected: it receives
  everything over OTLP, so keeping the Prometheus pull of `/metrics` (D1) would mean reconfiguring its
  internal collector, which is less visible than three small services in one compose file.

### D6. Traces on only in Development and Test, and only with an OTLP endpoint configured

A host registers tracing when its environment is Development or Test (as in D2) **and** the configuration has
a non-empty `OTEL_EXPORTER_OTLP_ENDPOINT`. Otherwise no tracer provider is registered at all.

- Where the endpoint is set (user decision, 2026-12-22): a second launch profile `http-telemetry` in each
  host's `launchSettings.json`, identical to `http` plus `OTEL_EXPORTER_OTLP_ENDPOINT=http://localhost:4317`
  and placed after it, chosen in the IDE or with `dotnet run --launch-profile http-telemetry`; and
  `test-mode.sh`, which exports the variable before `dotnet run` (the `http` profile it gets does not set it,
  so the exported value stays).
- Where it is not set, on purpose: the `http` profile and every `appsettings` file. CI starts the website with
  `dotnet run`, which applies the first profile (`http`) and, running in Development, loads
  `appsettings.Development.json` (Context); setting the endpoint in either would make the CI job export to
  nowhere.
- *Alternative: `appsettings.Development.json`.* Rejected after the Context finding: CI loads it.
- *Alternative: user secrets per machine.* Rejected: a one-time setup per developer and per host, and the
  website project has no `UserSecretsId` yet.
- *Alternative: on in Development and Test like metrics, with the exporter's default endpoint.* Rejected: CI
  and the integration tests would record traces and keep failing to send them.
- *Alternative: a separate on/off setting.* Rejected: the endpoint has to be configured anyway; its presence
  is the switch.
- Starting the website in test mode by hand (without `test-mode.sh`) means exporting the variable first; the
  README says so.

### D7. Which spans

- `AddAspNetCoreInstrumentation()` with the `/metrics` filter (D4): incoming HTTP requests, named by route.
  The Blazor WebSocket request (`/_blazor`) stays one long span for the life of the connection; clicks and
  navigation are their own traces (next point), so this is accepted.
- Website only: `AddSource("Microsoft.AspNetCore.Components", "Microsoft.AspNetCore.Components.Server.Circuits")`:
  circuit start, navigation and event handling, one trace per handled event.
- `AddHttpClientInstrumentation()`: outgoing calls, as children of the request or event that made them.
- `AddSource("Npgsql")`: PostgreSQL queries in the Development environment. In the Test environment the
  website uses the in-memory database, so browser test runs show no query spans.
- MCP server only: `AddSource("Experimental.ModelContextProtocol")`: one span per MCP request with its method
  and tool name.
- Sampling: everything (the default parent-based always-on sampler). Export in batches in the background, so a
  request never waits for the exporter, and a failed export is dropped without affecting the application
  (spec "Applications keep working without the stack").
- No credentials (spec "No credentials in traces"): keep the instrumentations' defaults, which redact query
  string values and record no headers or bodies; do not turn on request or response enrichment; Npgsql records
  no parameter values. Integration tests guard these defaults against changes in later versions.

Whether the event span is the parent of the calls made inside the handler is checked against live traces; if
the runtime does not nest them, the design records what it shows instead and the spec scenario is revisited.
Checked during implementation (task 6.2): the PostgreSQL spans of a click are children of its
`Event onclick -> ...` span, and an outgoing `HttpClient` span is a child of the request that made it.

### D8. One small setup class per host, not a shared project

Each host gets its own extension (website: `Observability/TelemetrySetup.cs`, namespace
`Fiszki.Observability`; MCP server: `Fiszki.McpServer/Observability/TelemetrySetup.cs`). Both contain the same
few dozen lines: register metrics (D2, D3) and tracing (D6, D7) when allowed, and map `/metrics`. Only
`Program` calls them, and they depend on no other Fiszki namespace, so the cycle rule holds.

- *Alternative: a shared `Fiszki.Observability` project.* Rejected: the architecture tests state that the hosts
  share only Services and Database; a third shared project for this little code changes that, and needs
  another `DefaultItemExcludes` entry in `Fiszki.csproj`.
- *Alternative: put it in `Fiszki.Services`.* Not possible: mapping an endpoint is ASP.NET Core, which
  Services must not depend on.
- *Alternative: one source file linked into both projects.* Rejected: a hidden coupling that the project
  structure does not show.

### D9. Packages and versions

Both hosts reference the same versions of `OpenTelemetry.Extensions.Hosting`,
`OpenTelemetry.Instrumentation.AspNetCore`, `OpenTelemetry.Instrumentation.Http`,
`OpenTelemetry.Exporter.OpenTelemetryProtocol` (stable) and `OpenTelemetry.Exporter.Prometheus.AspNetCore`,
which has only prerelease versions: pin the newest beta exactly, compatible with the stable packages chosen.
`Fiszki.Tests` and `Fiszki.McpServer.Tests` reference `OpenTelemetry.Exporter.InMemory` at the same version to
capture spans in integration tests. Upgrades of the Prometheus exporter are reviewed by hand. No Npgsql or
Blazor instrumentation package is needed: their sources are subscribed by name.

### D10. The local stack in `monitoring/`

The folder was first planned as `observability/` (lower case). Renamed during implementation: on case-insensitive file
systems (macOS, Windows) it is the same folder as the website's `Observability/` code folder (D8), while on
Linux it is a different one, and its `DefaultItemExcludes` entry would drop the website's telemetry code from
the build on some systems only.

```
monitoring/
  compose.yaml                         Prometheus + Tempo + Grafana, pinned image versions
  prometheus/prometheus.yml            scrape_interval 5s, three jobs
  tempo/tempo.yaml                     OTLP receivers, local storage, retention
  grafana/provisioning/datasources/    Prometheus and Tempo data sources
  grafana/provisioning/dashboards/     dashboard provider
  grafana/dashboards/fiszki.json       the Fiszki dashboard
```

- Prometheus jobs, all on `/metrics` over plain HTTP: `fiszki-website-development` (port 5290),
  `fiszki-website-test` (port 5000) and `fiszki-mcp-server` (port 5300), at `host.docker.internal`, with
  `extra_hosts: host.docker.internal:host-gateway` in the compose file so the name resolves under Docker and
  Podman. A target that is not running shows as down; the others keep being collected.
- Tempo in single-binary mode: OTLP over gRPC (4317) and HTTP (4318) published to the host, local block
  storage in a named volume, 7-day retention. Its query API stays inside the compose network for Grafana. The
  applications run on the host and send to `localhost:4317`, so the push needs no host-name tricks.
- Prometheus data in a named volume with a 7-day retention, so a restart of the stack keeps recent test runs.
  It runs with `--enable-feature=created-timestamp-zero-ingestion` (added during implementation, see Risks).
- Grafana with anonymous access as Admin and the login form disabled, so dashboards, Explore and trace search
  all work without signing in. The provisioned dashboard cannot be overwritten from the UI; the JSON file is
  its source.
- All published ports on `127.0.0.1` only (Grafana 3000, Prometheus 9090, Tempo 4317 and 4318): the
  applications already listen on localhost, and this keeps an Admin-without-login Grafana and an open trace
  receiver off the local network.
- `Fiszki.csproj` adds `monitoring/**` to `DefaultItemExcludes`, so the dashboard JSON does not become
  website content.

### D11. The Fiszki dashboard

One dashboard of our own, with a variable for the application, and rows for: request rate and p95 duration by
route, 4xx/5xx responses, active and connected Blazor circuits, active SignalR connections, outgoing calls and
their duration by destination host, process memory, GC and CPU, and a table of the application's most recent
traces from Tempo (filtered by `service.name`), each row opening the trace.

Settled during implementation, against live output (task 5.4):

- Outgoing-call panels leave out `server_port` 4317/4318: the OTLP exporter's own gRPC calls to the local stack
  show up in the runtime's `HttpClient` metrics (the SDK suppresses only their spans).
- Requests that match no endpoint (static files, 404s) have no `http_route`; the panels name them
  "(no route: static files, 404)" instead of Grafana's "Value".
- The traces table leaves out `ComponentHub/OnRenderCompleted`, the acknowledgement a browser sends after every
  Blazor render, which otherwise fills the table; Explore still shows it.
- Added beyond the list above: "UI events handled" (Blazor `handle_event`), the number of clicks and other UI
  events a test run caused, and two MCP panels by JSON-RPC method. The MCP SDK's metric carries the method only;
  the tool name is on the span.
- The dashboard is also Grafana's home page. Grafana does not always notice an edited `fiszki.json` on a bind
  mount; restarting the `grafana` service reloads it (README).
- The JSON is generated once and then edited as a file; no generator is kept in the repository.

- *Alternative: import the ready-made ASP.NET Core dashboards from grafana.com.* Rejected as the main
  dashboard: they do not show Blazor circuits, outgoing calls by host or traces, which is what a browser test
  run is about. They can be added next to it later.

### D12. Documentation

A "Local monitoring" section in `README.md`: start the stack (`docker compose` or `podman compose` with
`-f monitoring/compose.yaml`), run the website in test mode (`test-mode.sh`) or in development (the
`http-telemetry` profile, or `http` for metrics only), run the browser tests, open Grafana for the dashboard
and the trace search, and how to send traces when starting the website in test mode without `test-mode.sh`. It names no cloud resources
or their configuration.

## Risks / Trade-offs

- [The Prometheus exporter is prerelease and can change incompatibly] → Pinned exact version, upgraded by
  hand; if it is ever dropped, switch metrics to OTLP into Prometheus's OTLP receiver without changing the
  spec.
- [A container cannot reach an application listening on the host's localhost, especially under Podman on
  macOS] → Only the Prometheus pull is affected (traces are pushed to a published port). Verified with both
  runtimes during implementation; if one fails, the README documents starting the applications with
  `--urls http://0.0.0.0:<port>` for that runtime.
- [On macOS the AirPlay Receiver listens on `*:5000`, the browser-test port. If Prometheus scrapes it before the
  website in test mode starts, it keeps a keep-alive connection to AirPlay and the target stays down (HTTP 403)]
  → Found during implementation (task 5.3). The README says to turn the AirPlay Receiver off, or to restart
  Prometheus after starting test mode. `test-mode.sh`'s own readiness check is fooled the same way; that
  predates this change and is left as is.
- [A counter series Prometheus has not seen before gets no `rate()` or `increase()` for its first value, so the
  first OpenRouter call or the first request to a route can be missing from the graphs] → Prometheus runs with
  `created-timestamp-zero-ingestion`: the apps publish start timestamps over OpenMetrics, so Prometheus adds a
  zero at the series' start. The .NET exporter's start time is the app's start, so the "at a glance" totals
  count those first values when the selected range covers the app's start; short-window rate graphs can still
  miss the very first one.
- [Prometheus metric names differ from the OpenTelemetry instrument names (dots, units, `_total`)] → The
  dashboard queries are written against a live `/metrics`, not from documentation.
- [Blazor activity names and nesting differ from the documentation] → Checked against live traces (D7); the
  dashboard and README use what the runtime actually emits.
- [Running the website with the `https` profile redirects the scrape to an HTTPS address the container cannot
  use] → The README says to use the `http` profile (the default of `dotnet run`) when watching metrics.
- [With the telemetry profile or `test-mode.sh`, traces are sent also when the stack is not running] → Batched
  background export drops what it cannot send; the application is unaffected (spec "Applications keep working
  without the stack"), checked by hand in the tasks.
- [Many small traces for static files during page loads] → Accepted: they are part of the traffic of a test
  run; trace search and the dashboard table filter by route or duration when needed.
- [Instrumentation defaults on redaction change in a later version] → Integration tests assert that query
  values and tokens do not appear in spans.
- [Metrics collected in the CI browser-test job] → Accepted (D2): small in-memory cost, no exposure, since the
  runner is discarded. No traces there (D6).
- [`/metrics` is unauthenticated] → Only in Development and Test, on localhost, and it carries no user data
  (route templates only, spec "No user data in metrics").
- [Blazor circuit metrics and Blazor spans cannot be checked in process] → Checked by hand with the stack and
  the browser tests (tasks); HTTP, runtime, gating and redaction are covered by integration tests.

## Migration Plan

Nothing to migrate: the deployed applications run in the production environment, where nothing changes.
Rollback is a revert of the change. Developers need Docker or Podman only to use the stack; building and
testing need nothing new.
