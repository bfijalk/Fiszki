# Proposal

## Why

Fiszki has no telemetry, so there is no way to see how much traffic a test run generates: how many requests
and Blazor circuits it opens, how long they take, or how many calls it makes to OpenRouter, which cost money.
Nor is there a way to see what a single interaction did: which queries and outgoing calls one click caused,
and where its time went. Server logs do not show it either: the website is Blazor Server, so most of what a
browser test does (clicks, typing, navigation) travels over one SignalR connection, not as separate HTTP
requests. The goal is to watch this while developing and testing locally; running a monitoring stack in the
cloud would add a recurring cost to a hobby project and is not needed for that.

## What Changes

- The website and the MCP server collect metrics with OpenTelemetry: incoming HTTP requests, Kestrel
  connections, Blazor circuits, SignalR connections, outgoing HTTP calls (OpenRouter, OAuth client metadata
  documents), MCP requests and the .NET runtime.
- Both applications serve these metrics in the Prometheus text format at `/metrics`, without authentication,
  but only when they run in the Development or Test environment. Anywhere else, the deployed applications
  included, they collect no metrics and `/metrics` does not exist.
- Both applications also record traces with OpenTelemetry: incoming HTTP requests, Blazor circuit start,
  navigation and event handling (one trace per click), outgoing HTTP calls, PostgreSQL queries and MCP
  requests with their tool name. They send them over OTLP to the local stack, again only in the Development
  or Test environment, and only when an OTLP endpoint is configured: a dedicated `http-telemetry` launch
  profile of each application and the test-mode start script set it; the default launch profile, the CI
  pipeline and the integration tests do not. Sending
  traces never blocks or fails a request when the stack is not running.
- The repository gets a local monitoring stack, started with one compose command (Docker or Podman):
  Prometheus, which collects the metrics of the website (development and test-mode ports) and of the MCP
  server every few seconds; Tempo, which receives and stores the traces; and Grafana, viewable without signing
  in, with both data sources and a Fiszki dashboard (metrics and recent traces) ready on start.
- `README.md` explains how to start the stack and watch the traffic and traces of a test run.
- Unchanged: the CI/CD pipeline, the deployments and the monitoring already configured on the deployed
  website. Out of scope: log export, custom business metrics (such as generated flashcards or OpenRouter
  tokens), linking traces to the names of individual tests, and any monitoring of the deployed applications.

## Capabilities

### New Capabilities
- `observability`: which metrics and traces the website and the MCP server produce, where and in which
  environments they expose or send them, and the local stack that collects and shows them.

### Modified Capabilities
_None._ The `mcp-server` requirements still hold: `/metrics` is not an MCP endpoint, runs no tool and returns
no Fiszki data, and traces never carry the client's access token.

## Impact

- Code: `Program.cs` and `Fiszki.McpServer/Program.cs` register OpenTelemetry and map `/metrics`, each through
  a small extension of its own host. No change to `Fiszki.Services` or `Fiszki.Database`.
- Configuration: a new `http-telemetry` launch profile in both `launchSettings.json` files and `test-mode.sh`
  point to the local OTLP endpoint. The default `http` profile and the `appsettings` files, which CI also
  uses, do not.
- Dependencies: OpenTelemetry packages in both hosts, including the OTLP exporter. The Prometheus exporter for
  ASP.NET Core has no stable release yet, so a prerelease version is pinned (see design.md). The test projects
  get the in-memory exporter to check traces.
- New files: the compose file and the Prometheus, Tempo and Grafana configuration (data sources, dashboard).
  `Fiszki.csproj` must keep them out of the website's build output.
- Tests: integration tests in both hosts for `/metrics` (served in Development and Test, absent otherwise) and
  for traces (recorded only with an OTLP endpoint in Development or Test, nothing for `/metrics`, no
  credentials). Architecture tests are unchanged and must keep passing.
- Documentation: `README.md`. The About Technicalities page is not changed. Wiki pages are refreshed by the
  wiki ingest when the change is archived.
- No change to cloud resources or their configuration.
