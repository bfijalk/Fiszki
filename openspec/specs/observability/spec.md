# observability Specification

## Purpose

Lets a developer see the traffic the Fiszki website and MCP server handle while they run locally, a browser
test run included: which metrics and traces the applications produce, where and in which environments they
expose or send them, and the local stack that collects and shows them.

## Requirements

### Requirement: Metrics endpoint in the Development and Test environments
When the website or the MCP server runs in the Development environment (local development, including the
test mode the browser tests use) or the Test environment (the in-process integration tests), it SHALL serve its current metrics at `/metrics` in the
Prometheus text exposition format, to any caller and without authentication.

#### Scenario: Website in local development
- **WHEN** the website runs in the Development environment and a client requests `GET /metrics`
- **THEN** the website answers HTTP 200 with its metrics in the Prometheus text format

#### Scenario: Website in the Test environment
- **WHEN** the website runs in the Test environment and a client requests `GET /metrics`
- **THEN** the website answers HTTP 200 with its metrics in the Prometheus text format

#### Scenario: MCP server without an access token
- **WHEN** the MCP server runs in the Development environment and a client requests `GET /metrics` without
  an access token
- **THEN** the MCP server answers HTTP 200 with its metrics, not HTTP 401

### Requirement: No metrics outside the Development and Test environments
In every other environment, the deployed applications included, the website and the MCP server SHALL NOT
collect metrics and SHALL NOT serve `/metrics`. This holds also when the website uses its in-memory test
database in another environment.

#### Scenario: Deployed website
- **WHEN** the website runs in the production environment and a client requests `GET /metrics`
- **THEN** the website answers HTTP 404 and returns no metrics

#### Scenario: Deployed MCP server
- **WHEN** the MCP server runs in the production environment and a client requests `GET /metrics`
- **THEN** the MCP server answers HTTP 404 and returns no metrics

#### Scenario: Test database outside the Test environment
- **WHEN** the website runs in the production environment with its in-memory test database switched on, and
  a client requests `GET /metrics`
- **THEN** the website answers HTTP 404 and returns no metrics

### Requirement: HTTP and runtime metrics
The metrics of each application SHALL cover incoming HTTP requests and their duration (by route template,
method and status code), server connections, outgoing HTTP calls and their duration (by destination host),
and the .NET runtime: memory, garbage collection, thread pool and CPU time.

#### Scenario: Request to a page
- **WHEN** a client requests a page of the website and then `GET /metrics`
- **THEN** the metrics contain a request duration series for that page's route template and status code

#### Scenario: Outgoing call
- **WHEN** the website has made an outgoing HTTP call, such as a call to OpenRouter, and a client then
  requests `GET /metrics`
- **THEN** the metrics contain a client request duration series for the destination host

#### Scenario: Runtime
- **WHEN** a client requests `GET /metrics` from either application
- **THEN** the metrics contain the application's memory, garbage collection and thread pool series

### Requirement: Blazor circuit and SignalR metrics
The website's metrics SHALL include the number of active and of connected Blazor circuits, the duration of
closed circuits and the number of active SignalR connections, so that interaction over a circuit, which sends
no HTTP request, is visible.

#### Scenario: Interactive page opened
- **WHEN** a browser opens an interactive page of the website and keeps it open
- **THEN** the active circuit count and the active SignalR connection count in `/metrics` are each at least 1

#### Scenario: Page closed
- **WHEN** the browser closes that page
- **THEN** the connected circuit count drops, and once the website ends the disconnected circuit, the active
  circuit count drops and the circuit duration metric records one more closed circuit

### Requirement: Collecting metrics is not counted as traffic
Requests to `/metrics` SHALL NOT be counted in the HTTP request metrics and SHALL NOT produce traces, so that
collecting the metrics does not appear as application traffic.

#### Scenario: Repeated collection
- **WHEN** a client requests `GET /metrics` several times
- **THEN** the HTTP request metrics contain no series for the `/metrics` route

#### Scenario: No trace for collection
- **WHEN** the application sends traces and a client requests `GET /metrics`
- **THEN** the application records no trace for that request

### Requirement: No user data in metrics
Metric names and labels SHALL NOT contain user data: no user ids, email addresses, flashcard content, access
tokens, authorization codes or query string values. Requests SHALL be labelled with their route template, not
their concrete path.

#### Scenario: Signed-in user's request
- **WHEN** a signed-in user opens a page whose address contains an id, and a client then requests
  `GET /metrics`
- **THEN** the metrics label that request with the route template and contain neither the id nor the user's
  email address

#### Scenario: OAuth request with a query string
- **WHEN** a client sends an OAuth request whose query string carries a client id and a state value, and then
  requests `GET /metrics`
- **THEN** the metrics contain neither value

### Requirement: Traces in the Development and Test environments
When the website or the MCP server runs in the Development or the Test environment and an OTLP endpoint is
configured, it SHALL record traces of its work and send them to that endpoint over OTLP. A telemetry launch
profile of each application and the repository's test-mode start script SHALL point to the local stack's OTLP
endpoint; the default launch profile, the CI pipeline and the integration tests SHALL NOT configure one.

#### Scenario: Request in local development
- **WHEN** the website is started with its telemetry launch profile, the stack runs, and a browser opens a
  page
- **THEN** the trace of that request reaches the stack's trace store under the website's service name

#### Scenario: Browser test run
- **WHEN** the website is started with the repository's test-mode script, the stack runs, and the developer
  runs the browser tests
- **THEN** the traces of the test run reach the stack's trace store

#### Scenario: No OTLP endpoint configured
- **WHEN** an application runs without an OTLP endpoint, as with its default launch profile or in the CI
  pipeline
- **THEN** it records and sends no traces

### Requirement: No traces outside the Development and Test environments
In every other environment, the deployed applications included, the website and the MCP server SHALL NOT
record or send traces, even when an OTLP endpoint is configured.

#### Scenario: Deployed application with an OTLP endpoint
- **WHEN** the website runs in the production environment with an OTLP endpoint configured and handles a
  request
- **THEN** it records and sends no trace

### Requirement: What a trace shows
Traces SHALL contain spans for incoming HTTP requests, Blazor circuit start, navigation and event handling,
outgoing HTTP calls, PostgreSQL queries, and MCP requests with their method and, for a tool call, the tool
name. Work done while handling a request or a Blazor event SHALL appear as child spans of that request or
event.

#### Scenario: Click that calls OpenRouter
- **WHEN** a user in the Development environment clicks a button that generates flashcards
- **THEN** one trace contains the span of that event handling and, as its child, the span of the outgoing
  call to OpenRouter with its destination host and duration

#### Scenario: Page that reads the database
- **WHEN** a page of the website handled in the Development environment queries PostgreSQL
- **THEN** the trace of that request or event contains a span for each query, as children of it

#### Scenario: MCP tool call
- **WHEN** an MCP client calls the tool `get_leaderboard` on the MCP server in the Development environment
- **THEN** the trace contains a span for the MCP request with the method `tools/call` and the tool name
  `get_leaderboard`

### Requirement: No credentials in traces
Spans SHALL NOT contain passwords, access tokens, authorization codes, client secrets, cookies, request or
response bodies, query string values or SQL parameter values.

#### Scenario: OAuth request with a query string
- **WHEN** a client sends an OAuth authorization request whose query string carries a code challenge and a
  state value
- **THEN** the span of that request contains neither value

#### Scenario: Sign-in
- **WHEN** a user signs in with an email address and a password
- **THEN** no span contains the password

#### Scenario: MCP request with an access token
- **WHEN** an MCP client sends a request with a bearer access token
- **THEN** no span contains the token

### Requirement: Applications keep working without the stack
When an OTLP endpoint is configured but nothing receives the traces, the website and the MCP server SHALL keep
handling requests normally: no request SHALL fail or wait because traces cannot be sent.

#### Scenario: Stack not running
- **WHEN** the website is started with its telemetry launch profile and the stack is not running
- **THEN** pages load and actions work as without tracing, and no error is shown to the user

### Requirement: Local monitoring stack
The repository SHALL provide a local monitoring stack, started with one command on a developer machine with
Docker or Podman, in which Prometheus collects the metrics of the website (both in local development and in
test mode) and of the MCP server at least every 5 seconds, and a trace store receives the
applications' traces over OTLP.

#### Scenario: Stack started with the applications running
- **WHEN** the developer starts the stack while the website and the MCP server run locally
- **THEN** Prometheus shows the running applications as up and stores their metrics

#### Scenario: An application not running
- **WHEN** the stack runs and one of the applications is not running
- **THEN** Prometheus shows that application as down and keeps collecting the others

#### Scenario: Traces received
- **WHEN** the stack runs and an application sends traces to its OTLP endpoint
- **THEN** the trace store keeps them and they can be found by the application's service name

### Requirement: Grafana without signing in
The stack SHALL include Grafana, which a visitor on the developer machine can view without signing in, with
Prometheus and the trace store configured as its data sources and a Fiszki dashboard available as soon as it
starts, with no manual setup.

#### Scenario: First start
- **WHEN** the developer starts the stack for the first time and opens Grafana in a browser
- **THEN** Grafana shows the Fiszki dashboard without asking to sign in

#### Scenario: Searching traces
- **WHEN** a visitor searches the traces of the website in Grafana and opens one
- **THEN** Grafana shows that trace's spans with their durations and parent-child structure, without asking
  to sign in

### Requirement: Dashboard shows the traffic of a test run
The Fiszki dashboard SHALL show, for each application, the request rate and duration by route, error
responses, outgoing HTTP calls by destination host, memory and CPU use, and a list of its most recent traces
that open the full trace, and for the website the active Blazor circuits and SignalR connections.

#### Scenario: Browser tests against test mode
- **WHEN** the stack runs, the website is started with the repository's test-mode script and the developer
  runs the browser tests
- **THEN** the dashboard shows the website's request rate, its active circuits and SignalR connections, and
  its outgoing calls by host changing while the tests run, and lists the traces of the run
