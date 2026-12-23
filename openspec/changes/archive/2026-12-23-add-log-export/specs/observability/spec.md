## ADDED Requirements

### Requirement: Logs sent to a configured log destination
When the website or the MCP server has an OTLP logs endpoint configured, it SHALL send its logs there over
OTLP, in any environment, the production environment included; without one it SHALL send none. The telemetry
launch profile of each application and the repository's test-mode start script SHALL point to the local stack's
log store; the default launch profile, the CI pipeline and the integration tests SHALL NOT configure one.

#### Scenario: Local development
- **WHEN** the website is started with its telemetry launch profile and the stack runs
- **THEN** the logs it writes at startup reach the stack's log store under the website's service name

#### Scenario: Browser test run
- **WHEN** the website is started with the repository's test-mode script, the stack runs, and the developer
  runs the browser tests
- **THEN** the logs written during the test run reach the stack's log store

#### Scenario: Deployed application
- **WHEN** the website runs in the production environment with a logs endpoint configured
- **THEN** it sends its logs to that endpoint, and still records no traces and serves no `/metrics`

#### Scenario: No logs endpoint configured
- **WHEN** an application runs without a logs endpoint, as with its default launch profile or in the CI
  pipeline
- **THEN** it sends no logs and writes them only to its console

### Requirement: What a sent log record carries
Each sent log record SHALL carry the application's service name, the environment name, its level, the component
that wrote it, its event name when it has one, the rendered message, and each value of the message as a field of
its own. A record written while a request or a Blazor event is traced SHALL carry that trace's and span's ids. A
record about an exception SHALL carry the exception's type, message and stack trace.

#### Scenario: Values as fields
- **WHEN** an application sends a log whose message contains values, such as a number of proposals
- **THEN** the record carries the rendered message and each value as a separate field that can be filtered on

#### Scenario: Log inside a traced request
- **WHEN** the website runs in the Development environment with both a traces and a logs endpoint, and a log is
  written while handling a request
- **THEN** the log record carries the trace id and the span id of that request's trace

#### Scenario: Environment of the record
- **WHEN** a deployed application sends a log
- **THEN** the record carries the name of the production environment

### Requirement: Which logs are sent
The website and the MCP server SHALL send their own logs from the Information level up, and the logs of the
frameworks and libraries they use only from the Warning level up, so that routine framework output, such as
database commands and the parameters of OAuth requests, is not sent.

#### Scenario: Database query
- **WHEN** the website in the Development environment queries the database to show a page
- **THEN** no log record of the database command is sent

#### Scenario: OAuth request
- **WHEN** the website handles an OAuth authorization request without an error
- **THEN** no informational log of the OAuth server component is sent

#### Scenario: Application start
- **WHEN** an application with a logs endpoint starts
- **THEN** its own informational startup logs are sent

### Requirement: No credentials or user content in logs
Logs of the website and the MCP server, whether sent or written to the console, SHALL NOT contain passwords,
access or refresh tokens, authorization codes, client secrets, OpenRouter API keys, cookies, request or response
bodies, query string values other than an OAuth client id, the text of flashcards, the source text of a
generation or the answers of the AI model.

#### Scenario: Sign-in
- **WHEN** a user signs in, or fails to, with an email address and a password
- **THEN** no log contains the password

#### Scenario: OAuth request with a query string
- **WHEN** a client sends an OAuth authorization request whose query string carries a code challenge and a
  state value
- **THEN** no log contains either value

#### Scenario: Own OpenRouter key
- **WHEN** a user saves their own OpenRouter key on the Account page
- **THEN** no log contains the key

#### Scenario: Flashcard generation
- **WHEN** a user generates flashcards from a source text
- **THEN** no log contains the source text or the text of the generated proposals

#### Scenario: Unreadable answer from OpenRouter
- **WHEN** OpenRouter answers with a body the website cannot read, or with an error body
- **THEN** no log contains that body

#### Scenario: Typing in the registration form
- **WHEN** a user types an email address and a password into the registration form
- **THEN** nothing they type is written to the logs

#### Scenario: MCP request with an access token
- **WHEN** an MCP client sends a request with a bearer access token
- **THEN** no log contains the token

### Requirement: How users are identified in logs
Logs SHALL identify a user only by their account id and by their email address masked as on the leaderboard: up
to two leading characters of the local part, then `***` and the domain. A full email address SHALL NOT appear in
logs. A value entered as an email address that is not one SHALL NOT appear in logs in any form.

#### Scenario: Masked email address
- **WHEN** a log names the user `jan.kowalski@example.com`
- **THEN** it contains `ja***@example.com` and does not contain `jan.kowalski@example.com`

#### Scenario: Value that is not an email address
- **WHEN** someone tries to sign in with a value in the email field that is not an email address, such as a
  password typed into the wrong field
- **THEN** no log contains that value or any part of it

## MODIFIED Requirements

### Requirement: Applications keep working without the stack
When an OTLP endpoint is configured but nothing receives the traces or the logs, or the log destination refuses
them, the website and the MCP server SHALL keep handling requests normally: no request SHALL fail or wait because
traces or logs cannot be sent.

#### Scenario: Stack not running
- **WHEN** the website is started with its telemetry launch profile and the stack is not running
- **THEN** pages load and actions work as without tracing, and no error is shown to the user

#### Scenario: Log destination unavailable
- **WHEN** a deployed application has a logs endpoint configured and the destination cannot be reached or
  refuses the logs
- **THEN** pages load and actions work as without sending logs, and no error is shown to the user

### Requirement: Local monitoring stack
The repository SHALL provide a local monitoring stack, started with one command on a developer machine with
Docker or Podman, in which Prometheus collects the metrics of the website (both in local development and in
test mode) and of the MCP server at least every 5 seconds, a trace store receives the applications' traces over
OTLP, and a log store receives their logs over OTLP.

#### Scenario: Stack started with the applications running
- **WHEN** the developer starts the stack while the website and the MCP server run locally
- **THEN** Prometheus shows the running applications as up and stores their metrics

#### Scenario: An application not running
- **WHEN** the stack runs and one of the applications is not running
- **THEN** Prometheus shows that application as down and keeps collecting the others

#### Scenario: Traces received
- **WHEN** the stack runs and an application sends traces to its OTLP endpoint
- **THEN** the trace store keeps them and they can be found by the application's service name

#### Scenario: Logs received
- **WHEN** the stack runs and an application sends logs to its logs endpoint
- **THEN** the log store keeps them and they can be found by the application's service name and level

### Requirement: Grafana without signing in
The stack SHALL include Grafana, which a visitor on the developer machine can view without signing in, with
Prometheus, the trace store and the log store configured as its data sources and a Fiszki dashboard available as
soon as it starts, with no manual setup.

#### Scenario: First start
- **WHEN** the developer starts the stack for the first time and opens Grafana in a browser
- **THEN** Grafana shows the Fiszki dashboard without asking to sign in

#### Scenario: Searching traces
- **WHEN** a visitor searches the traces of the website in Grafana and opens one
- **THEN** Grafana shows that trace's spans with their durations and parent-child structure, without asking
  to sign in

#### Scenario: Browsing logs
- **WHEN** a visitor opens Grafana's logs view while the applications send logs
- **THEN** it lists the logs of each application by service name and lets the visitor filter them by level and
  by field, without asking to sign in

#### Scenario: From a trace to its logs and back
- **WHEN** a visitor opens a trace in Grafana
- **THEN** they can open the logs written during that trace, and from a log record that carries a trace id
  they can open that trace

### Requirement: Dashboard shows the traffic of a test run
The Fiszki dashboard SHALL show, for each application, the request rate and duration by route, error
responses, outgoing HTTP calls by destination host, memory and CPU use, a list of its most recent traces that
open the full trace, and its most recent logs with their level, and for the website the active Blazor circuits
and SignalR connections.

#### Scenario: Browser tests against test mode
- **WHEN** the stack runs, the website is started with the repository's test-mode script and the developer
  runs the browser tests
- **THEN** the dashboard shows the website's request rate, its active circuits and SignalR connections, and
  its outgoing calls by host changing while the tests run, lists the traces of the run, and shows the logs
  written during the run
