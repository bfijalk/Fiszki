# observability Specification

## Purpose

Lets a developer see the traffic the Fiszki website and MCP server handle and what they do: locally, a browser
test run included, and, for logs, also in the deployed applications. It covers which metrics, traces and logs the
applications produce, what a log may and may not contain, where and in which environments they expose or send
them, and the local stack that collects and shows them.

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
outgoing HTTP calls, database queries, and MCP requests with their method and, for a tool call, the tool
name. Work done while handling a request or a Blazor event SHALL appear as child spans of that request or
event.

#### Scenario: Click that calls OpenRouter
- **WHEN** a user in the Development environment clicks a button that generates flashcards
- **THEN** one trace contains the span of that event handling and, as its child, the span of the outgoing
  call to OpenRouter with its destination host and duration

#### Scenario: Page that reads the database
- **WHEN** a page of the website handled in the Development environment queries the database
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

### Requirement: Startup is logged
At start, each application SHALL log which database it uses and whether that database can be reached. The
website SHALL also log whether AI generation and the OAuth authorization server are available, and the reason
when either is not. A setup that stops a feature from working SHALL be logged at the Error or Critical level.

#### Scenario: Database cannot be reached
- **WHEN** the MCP server starts and its database cannot be reached
- **THEN** it logs an Error saying the database is unreachable

#### Scenario: Test mode
- **WHEN** the website starts in test mode
- **THEN** it logs that it uses the in-memory test database and how many users and flashcards were seeded

#### Scenario: OAuth switched off
- **WHEN** the website starts and its OAuth signing or encryption keys cannot be loaded
- **THEN** it logs a Critical event saying OAuth is switched off and why, without any key material

### Requirement: Start does not wait for the database
Neither application SHALL wait for its database before it answers requests. Each SHALL check the database after
it has started, retrying for a limited time, and SHALL log the database as unreachable only when no attempt
succeeded within that time.

#### Scenario: Slow first connection
- **GIVEN** the website's database accepts its first connection only after a while
- **WHEN** the website starts and a visitor opens the home page
- **THEN** the home page is shown without waiting for the database, the website logs that the database is
  reachable once a connection succeeds, and it logs no unreachable database

#### Scenario: Database stays unreachable
- **WHEN** an application starts and no connection to its database succeeds within the time limit
- **THEN** it logs an Error saying the database is unreachable, and keeps answering requests

### Requirement: Sign-in and registration are logged
The website SHALL log at Information a successful registration, sign-in and sign-out with the account id. It
SHALL log at Warning a refused registration or sign-in with its reason, the masked email address and, when the
account exists, the account id; and the start of throttling and each attempt refused by it, with the masked email
address.

#### Scenario: Wrong password
- **WHEN** a user tries to sign in to an existing account with a wrong password
- **THEN** a Warning is logged with the reason "wrong password", the account id and the masked email address,
  and without the password

#### Scenario: Unknown account
- **WHEN** someone tries to sign in with an address that has no account
- **THEN** a Warning is logged with the reason "unknown account" and the masked email address, and without an
  account id

#### Scenario: Throttling starts
- **WHEN** failed sign-ins for one address reach the limit and further attempts are blocked
- **THEN** a Warning is logged that throttling started for the masked email address, and each blocked attempt is
  logged as refused by throttling

#### Scenario: Successful sign-in and sign-out
- **WHEN** a user signs in on the website and later signs out
- **THEN** an Information event is logged for each, with the account id

### Requirement: Account changes are logged
The website SHALL log at Information a changed password and a saved or removed own OpenRouter key, with the
account id and, for a saved key, its state. It SHALL log at Warning a refused password change or key save with
its reason, and a saved key that can no longer be read.

#### Scenario: Password changed
- **WHEN** a user changes their password on the Account page
- **THEN** an Information event is logged with the account id

#### Scenario: Key rejected by OpenRouter
- **WHEN** a user saves an own OpenRouter key that OpenRouter rejects
- **THEN** a Warning is logged with the account id and the reason, and without the key

#### Scenario: Saved key cannot be read
- **WHEN** a user's saved key cannot be decrypted, for example after the encryption key was changed
- **THEN** a Warning is logged with the account id

### Requirement: Flashcard changes are logged
The website SHALL log at Information each flashcard created, edited, archived, restored or deleted, with the
account id and the flashcard id, and at Warning each refused change with its reason. These logs SHALL NOT contain
the text or the tags of a flashcard.

#### Scenario: Flashcard archived
- **WHEN** a user archives one of their flashcards
- **THEN** an Information event is logged with the account id and the flashcard id, and without its text

#### Scenario: Edit refused
- **WHEN** a user's edit of a flashcard is refused because it was changed in the meantime
- **THEN** a Warning is logged with the account id, the flashcard id and the reason

### Requirement: AI generation is logged
The website SHALL log a generation refused because AI is unavailable (Warning, with the availability state), and
a generation queued, completed and cancelled (Information) with the job id, the account id, the length of the
source text, whose key is used, the number of proposals and the duration. It SHALL log a failure by its kind, at
Warning for an expected one and at Error otherwise, with the number of proposals that arrived before it, and
saved proposals with their count.

#### Scenario: Generation completed
- **WHEN** a user generates flashcards and the generation completes
- **THEN** Information events are logged when the job is queued and when it completes, with the job id, the
  account id, the source text's length, the number of proposals and the duration, and without the source text

#### Scenario: Key rejected during generation
- **WHEN** OpenRouter rejects the key used for a generation
- **THEN** a Warning is logged with the job id and the failure kind, without a stack trace

#### Scenario: Unexpected failure
- **WHEN** a generation fails for a reason that is not a known refusal
- **THEN** an Error is logged with the job id, the failure kind and the exception

#### Scenario: Proposals saved
- **WHEN** a user saves the proposals they accepted
- **THEN** an Information event is logged with the account id and the number of flashcards saved

#### Scenario: Generation cancelled
- **WHEN** a user cancels a generation after 2 flashcards arrived
- **THEN** an Information event is logged with the job id, the account id, 2 proposals and the duration, and without the text of the proposals

#### Scenario: Answer breaks off
- **WHEN** the AI's answer breaks off after 12 flashcards arrived
- **THEN** the failure is logged by its kind with the job id and 12 proposals, and without the text of the answer

### Requirement: Streamed flashcards are not logged above Debug
While a generation streams its answer, the website SHALL NOT log the single flashcards or the parts of the answer
as they arrive above the Debug level, and SHALL NOT log their text at any level.

#### Scenario: Flashcards arriving
- **WHEN** a generation streams 20 flashcards
- **THEN** no Information record is written for the single flashcards as they arrive, and no record contains their text

### Requirement: Calls to OpenRouter are logged
The website SHALL log each completed call to OpenRouter at Information with the model, the duration and the
token usage, each call OpenRouter refuses at Warning with the HTTP status and OpenRouter's error code, and each
call that fails otherwise at Error. These logs SHALL NOT contain the prompt or the answer.

#### Scenario: Completed call
- **WHEN** a call to OpenRouter completes
- **THEN** an Information event is logged with the model, the duration and the prompt, completion and total
  token counts

#### Scenario: Refused call
- **WHEN** OpenRouter answers a call with HTTP 429
- **THEN** a Warning is logged with the status and OpenRouter's error code

### Requirement: OAuth decisions are logged
The website SHALL log at Information consent granted or denied and authorization codes and tokens issued, with
the client id, account id, scopes and, for tokens, grant type. It SHALL log every error response of the
authorization server with its endpoint, client id and error code, at Information for `access_denied`,
`login_required` and `consent_required` and at Warning otherwise, and each request refused by the rate limit.

#### Scenario: Consent granted
- **WHEN** a signed-in user allows an AI assistant on the consent page
- **THEN** an Information event is logged with the account id, the client id and the granted scopes

#### Scenario: Invalid authorization code
- **WHEN** a client exchanges an invalid or already used authorization code at the token endpoint
- **THEN** a Warning is logged with the token endpoint, the client id and the error code `invalid_grant`, and
  without the code or the code verifier

#### Scenario: Rate-limited request
- **WHEN** an authorization request is refused by the rate limit
- **THEN** a Warning is logged with the endpoint, and without the caller's IP address

#### Scenario: Client from a metadata document
- **WHEN** a client whose id is the address of a metadata document is used for the first time
- **THEN** an Information event is logged with that client id

### Requirement: Connected app changes are logged
The website SHALL log at Information each connected app a user disconnects, and the disconnection of all their
apps, with the account id, the application and the number of revoked tokens, and at Warning a revocation that did
not succeed.

#### Scenario: App disconnected
- **WHEN** a user disconnects one AI assistant on the Connected Apps page
- **THEN** an Information event is logged with the account id, the application and the number of revoked tokens

### Requirement: MCP requests are logged
The MCP server SHALL log at Warning each refused request with its reason: an invalid token, an inactive account, a
missing scope (with the tool and the scope) or a refused lookup (with the masked email address). It SHALL log
each tool call at Information with the tool, the account id, the client id and the duration, and each failed tool
call at Error.

#### Scenario: Tool call
- **WHEN** an MCP client calls `get_leaderboard` with a valid token
- **THEN** an Information event is logged with the tool name, the account id, the client id and the duration

#### Scenario: Missing scope
- **WHEN** an MCP client calls `get_user_flashcards` with a token that lacks the scope it needs
- **THEN** a Warning is logged with the tool name and the missing scope, and without the token

#### Scenario: Refused lookup
- **WHEN** a regular user asks `get_user_flashcards` for another user's address
- **THEN** a Warning is logged with the caller's account id, the reason and the masked email address

### Requirement: Unexpected errors in pages are logged
When a page of the website catches an exception it did not expect while handling an action, the website SHALL log
an Error with the page, the action, the account id when a user is signed in, and the exception. What the user is
shown SHALL stay as it is.

#### Scenario: Leaderboard cannot be loaded
- **WHEN** loading the leaderboard fails with an unexpected exception
- **THEN** an Error is logged with the page, the action and the exception, and the page shows its usual message

### Requirement: Routine reads are not logged above Debug
Reading data, such as listing flashcards, showing the leaderboard or polling the status of a generation, SHALL
NOT be logged above the Debug level, so that the logs show what changed and what went wrong.

#### Scenario: Browsing
- **WHEN** a signed-in user opens the flashcard list and the leaderboard and waits for a generation to finish
- **THEN** no Information record is written for the reads or for the status checks

### Requirement: Log events have stable names
Every event the applications log themselves SHALL have an event name that is unique across both applications and
that stays the same from one version to the next, so that a search by event name keeps finding the same kind of
event.

#### Scenario: Search by event name
- **WHEN** a developer searches the logs for the event name of refused sign-ins
- **THEN** only refused sign-ins are found, from every place where a sign-in can be refused
