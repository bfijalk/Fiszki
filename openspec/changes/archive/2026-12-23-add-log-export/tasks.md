# Tasks

## 1. Conventions and masking

- [x] 1.1 Add `Microsoft.Extensions.Diagnostics.Testing` to `Fiszki.Tests` at the version matching the
  `Microsoft.Extensions.*` 10.0 packages already used (design D8); verify `dotnet restore Fiszki.sln` and
  `dotnet build Fiszki.sln --configuration Release` succeed with no new warnings
- [x] 1.2 Add a masking method for logs to `EmailMasker`. It returns the leaderboard mask for a well-formed
  address and `(not an email)` for any other value: null, empty, no `@`, several `@`, an empty local part or
  domain, or text with spaces such as a password (design D6). Leave the leaderboard method unchanged. Add unit
  tests for each case, including that the result for a password-like value contains none of its characters
  (spec "How users are identified in logs"); verify `dotnet test Fiszki.Tests` passes, `EmailMaskerTests`
  included
- [x] 1.3 Add a convention test to `Fiszki.ArchitectureTests`. It reflects over the website, `Fiszki.Services`
  and MCP server assemblies for methods marked `[LoggerMessage]` and checks that event ids and event names are
  unique and that every id lies in 1000-7999 (design D5); verify `dotnet test Fiszki.ArchitectureTests` passes

## 2. Log export in both hosts

- [x] 2.1 Extend the website's `Observability/TelemetrySetup.cs` to add the OpenTelemetry logging provider with
  the OTLP exporter when `OTEL_EXPORTER_OTLP_LOGS_ENDPOINT` is not empty, in any environment. Today's early
  return outside Development and Test must not skip it. Use:
  - the resource `service.name` `fiszki-website` and `deployment.environment.name`;
  - `IncludeFormattedMessage = true` and `IncludeScopes = false`;
  - HTTP/protobuf unless `OTEL_EXPORTER_OTLP_LOGS_PROTOCOL` is set;
  - batched export.

  Leave the metrics and trace conditions as they are (design D1, D2, D3). Add
  `OTEL_EXPORTER_OTLP_LOGS_ENDPOINT=http://localhost:3100/otlp/v1/logs` to the `http-telemetry` profile in
  `Properties/launchSettings.json`, and leave the `http` profile and every `appsettings` file without it.
  Verify the solution builds and `dotnet test Fiszki.ArchitectureTests` passes.
- [x] 2.2 Make the same change in `Fiszki.McpServer/Observability/TelemetrySetup.cs` with service name
  `fiszki-mcp-server`, and add the same variable to the MCP server's `http-telemetry` profile; verify the
  solution builds and `dotnet test Fiszki.ArchitectureTests` passes
- [x] 2.3 Set Warning for `Microsoft`, `System`, `OpenIddict`, `ModelContextProtocol` and `Npgsql`, and keep
  Information for `Microsoft.Hosting.Lifetime`, under `Logging:LogLevel` in `appsettings.json` of both hosts
  (design D4). Check that no `appsettings.*.json` overrides these keys. Verify by running the website with the
  `http` profile against PostgreSQL, signing in, and checking that the console shows no EF Core database command
  and no OpenIddict Information line, while startup lines still appear.
  - Checked on 2026-12-22 with the Release build in the Development environment against the local PostgreSQL,
    on a spare port. Instead of a sign-in through the UI, it used the startup database queries (the OAuth client
    seeder) and an OAuth authorization request with distinctive `state` and `code_challenge` values, which
    exercise the same EF Core and OpenIddict categories. With the new levels the console had no EF Core command,
    no OpenIddict line and neither value; `Microsoft.Hosting.Lifetime` and Fiszki's startup lines were there.
    The same run with `OpenIddict` and `Microsoft` back at Information gave 3 EF Core commands, 6 OpenIddict lines
    and the `state` value in the extracted request, which confirms design D4.
- [x] 2.4 Make `test-mode.sh` export `OTEL_EXPORTER_OTLP_LOGS_ENDPOINT`, defaulting to
  `http://localhost:3100/otlp/v1/logs` unless already set, next to the trace endpoint (design D2); verify with
  `bash -n test-mode.sh`, and by the stack check in task 5.2
- [x] 2.5 Turn the refusal log of `ClientMetadataDocumentResolver` (line 103) into a `[LoggerMessage]` event in
  the 5000 range, so the tests below have an event with a name (design D5). Add a website logging factory in
  `Fiszki.Tests/Integration/Observability`, in the Test environment, with the logs endpoint on a closed port and
  the in-memory exporter on the logging provider. Add integration tests:
  - an OAuth authorization request whose metadata-document `client_id` cannot be resolved writes a record with
    `service.name` `fiszki-website`, `deployment.environment.name` `Test`, the rendered message, `ClientId` as a
    field and its event name;
  - with the trace endpoint also set, that record carries the trace id of the request's server span;
  - without the logs endpoint nothing is captured;
  - in the Production environment with `TestMode=true` and the logs endpoint, records are captured while no
    span is recorded and `/metrics` answers 404;
  - no captured record comes from an EF Core or OpenIddict category below Warning.

  Spec requirements: "Logs sent to a configured log destination", "What a sent log record carries", "Which logs
  are sent". If the event name is not sent, turn on `OTEL_DOTNET_EXPERIMENTAL_OTLP_EMIT_EVENT_LOG_ATTRIBUTES` in
  both `appsettings.json` files and record the finding in design D3. Verify `dotnet test Fiszki.Tests` passes.
  - Done in `LoggingTests`, `TracedLoggingTests` and `LogDestinationTests`, with a capturing exporter next to the
    OTLP one (`LogCapture.cs`). A raw OTLP export (captured with `nc`, then with the SDK's self-diagnostics) showed
    that the exporter ignored `OTEL_EXPORTER_OTLP_LOGS_ENDPOINT` and posted to `localhost:4318`. The hosts now set
    the logs endpoint, headers and protocol on the log exporter themselves (design Context and D2), guarded by
    `LogsGoToTheLogsEndpointWithItsHeaders_NotToTheTraceEndpoint`, which runs a real OTLP receiver. The event name is
    sent by default, so the experimental setting stays off (design D3). An endpoint that is not an address switches
    the export off (test `AnEndpointThatIsNotAnAddress_...`). `Fiszki.ArchitectureTests` also checks that the
    convention test finds the first event.
- [x] 2.6 Add integration tests in `Fiszki.McpServer.Tests`:
  - with the logs endpoint on a closed port and the in-memory exporter, an administrator's `get_user_flashcards`
    for another user writes a record with `service.name` `fiszki-mcp-server` and the two account ids as fields;
  - in the Production environment with the logs endpoint, records are captured while no span is recorded;
  - without the endpoint nothing is captured.

  Spec requirements: "Logs sent to a configured log destination", "What a sent log record carries". Verify
  `dotnet test Fiszki.McpServer.Tests` passes.

## 3. Today's statements brought in line

- [x] 3.1 Replace the `{Topic}` logs: in `GenerationService` with the job id and the source text's length, and in
  `OpenRouterFlashcardProposalGenerator` with the number of proposals and the source text's length. In `GenerationService.Fail`, log a rejected key, missing credits, a
  refused request and a rate limit as Warning without the exception, and anything else as Error with it. Turn
  the touched statements into `[LoggerMessage]` methods in the 4000 range (design D5, D7). Add `FakeLogger`
  tests: a distinctive source text appears in no record, and each failure kind gets its level (spec "No
  credentials or user content in logs", scenario "Flashcard generation"). Verify `dotnet test Fiszki.Tests`
  passes.
- [x] 3.2 In `OpenRouterChatService`:
  - log the schema name and the body's length instead of the response body (line 377);
  - log the status code, the correlation id and OpenRouter's error code instead of the error body (line 387);
  - keep only the status code and error code in the messages of the `OpenRouter*Exception`s (lines 393-418);
  - stop logging a cancelled request as Error (lines 73-77);
  - turn the touched statements into `[LoggerMessage]` methods in the 4000 range (design D7).

  Add tests with a fake HTTP handler that answers with an unreadable body and with an error body, each carrying
  a distinctive marker: no record and no exception message contains the marker, and a cancelled request writes
  no Error (spec scenario "Unreadable answer from OpenRouter"). Verify `dotnet test Fiszki.Tests` passes,
  `OpenRouterChatServiceTests` and `GenerationServiceTests` included.
- [x] 3.3 Change the `ConflictException` message in `UserService.RegisterAsync` to "An account with this email
  address already exists." and update `UserServiceTests` (design D7); verify `dotnet test Fiszki.Tests` passes,
  and that registering an existing address on the running website shows the new message
- [x] 3.4 Remove the debugging `Console.WriteLine` calls from `Register.razor` (lines 72, 78, 84, 90, 129)
  (spec scenario "Typing in the registration form"); verify `grep -n "Console.Write" Components/Pages/Register.razor`
  finds nothing and the solution builds
- [x] 3.5 Declare the shared Error event `PageActionFailed` (7000 range) once in the website's Components, with
  the page, the action and, when signed in, the account id (the `NameIdentifier` claim) as fields, plus the
  exception. Use it in place of the `Console.WriteLine` calls in `Login.razor`, `ConnectedApps.razor`,
  `Account.razor`, `Flashcards.razor` and `GeneratePage.razor.cs`, without any user input (design D5, D7).
  Verify `grep -rn "Console.Write" Components` finds nothing, the solution builds, and
  `dotnet test Fiszki.ArchitectureTests` passes.
- [x] 3.6 Replace the `Console.WriteLine` startup output of `Program.cs` (test mode, database initialisation and
  connection check, initialisation failure with the exception) and the seeding counts of `TestDataSeeder` with
  startup events in the 1000 range (design D7). Verify that `grep -n "Console.Write" Program.cs
  Fiszki.Services/Services/TestDataSeeder.cs` finds nothing, and that `./test-mode.sh` still prints the startup
  and seeding lines through the console logger.
  - The website's database events (`TestDatabaseUsed`, `DatabaseReachable`, `DatabaseUnreachable`,
    `DatabaseInitializationFailed`) are declared once in `Fiszki.Services.Hosting.StartupLog`, so the MCP server
    can use the same events in `add-application-logging` without a second definition of one name. Checked with
    the Release build instead of `./test-mode.sh`: in the Test environment with `--test-mode` the console showed
    `Fiszki[1001]` and `TestDataSeeder[1002]` with the counts (the host then could not bind port 5000, which the
    macOS AirPlay Receiver holds, as recorded in `add-local-observability`); in the Development environment it
    showed `Fiszki[1003] The database can be reached`.

## 4. Privacy guard

- [x] 4.1 Add an integration test with the website logging factory (task 2.5) that runs these flows, each with
  distinctive values:
  - a successful and a failed sign-in (email address and password);
  - a sign-in with a password-like value in the email field;
  - a registration, and a registration with an address already taken;
  - an OAuth authorization request (`state`, `code_challenge`);
  - saving an own OpenRouter key on the Account service;
  - a generation with the fake model (source text).

  Check that no captured record contains any of these values, or a full email address, in its message,
  attributes, exception message or stack trace (spec requirements "No credentials or user content in logs",
  "How users are identified in logs"; design D8). Verify `dotnet test Fiszki.Tests` passes.
- [x] 4.2 Add the same kind of test to `Fiszki.McpServer.Tests`: a tool call with a distinctive bearer token,
  and `get_user_flashcards` with an email argument, as an administrator and as a regular user. No captured record
  contains the token or the full address (spec scenario "MCP request with an access token"). Verify
  `dotnet test Fiszki.McpServer.Tests` passes.
- [x] 4.3 Check what OpenIddict and the MCP SDK write at Warning and above, using the factories to capture
  their records during failing flows:
  - an unknown client;
  - a wrong `redirect_uri`;
  - an invalid or reused authorization code;
  - an invalid refresh token;
  - an invalid or expired bearer token;
  - a missing scope.

  If any record holds a credential or a query string value, raise or filter that category and add the case to
  the privacy tests. Verify by recording what each library wrote, and any change, in design D4.
  - Recorded in design D4: no credential or request value at Warning and above; the levels stay as they are.

## 5. Local stack

- [x] 5.1 Make the stack changes of design D9:
  - add Loki to `monitoring/compose.yaml` with a pinned image version, single binary, filesystem storage in a
    named volume, a 7-day retention, `auth_enabled: false`, OTLP ingestion and port 3100 on `127.0.0.1` only;
  - add its configuration file under `monitoring/loki/`;
  - add the Loki data source (uid `loki`) with a derived field from the trace id to Tempo;
  - add a trace-to-logs link on the Tempo data source.

  Verify that `docker compose -f monitoring/compose.yaml config` (or `podman compose`) parses, that after `up -d`
  `curl http://localhost:3100/ready` answers ready, and that `dotnet publish Fiszki.csproj` still contains no
  file from `monitoring/`.
- [x] 5.2 With the stack running, start the website with the `http-telemetry` profile and through `test-mode.sh`,
  and the MCP server with its `http-telemetry` profile. In Grafana's Logs view:
  - find the logs of each application by service name;
  - filter them by level and by a field;
  - check that event names arrive;
  - open the logs of a trace from that trace, and the trace from a log record.

  Spec requirements: "Logs sent to a configured log destination" (local development and browser test run
  scenarios), "Local monitoring stack" (scenario "Logs received"), "Grafana without signing in" (scenarios
  "Browsing logs" and "From a trace to its logs and back"), "What a sent log record carries". Verify by noting
  the results, with Docker and with Podman, in this task.
  - Done on 2026-12-22 with Docker, with Release builds on spare ports (the developer's own instances on 5290 and
    5300 were left running): the website with the `http-telemetry` settings, the website in test mode with the
    `test-mode.sh` settings, and the MCP server. Loki listed both services (`service_name`, with
    `deployment_environment_name` as a label). Records carried the rendered line, each value as structured metadata
    (`ClientId`, `Error`), `trace_id`, `span_id`, `scope_name` and the level. Grafana's Logs view (Logs Drilldown)
    showed both services by level (screenshot taken with the Playwright CLI). A record's `trace_id` opened its trace
    in Tempo through Grafana, and the trace-to-logs query found the two records of that trace.
  - Found: Loki 3.7 does not keep the OTLP record's event name. Both hosts now add it as the attribute `event.name`
    (`LogEventNameProcessor`, design D3), so `| event_name="..."` works; the experimental exporter setting gave only
    the event id and is not used.
  - Podman: the Docker stack was in use, so only Loki was checked under Podman 5.7.1 (same image and configuration,
    on port 13100): it accepted the website's logs and found them by event name. The other services of the stack
    are unchanged since `add-local-observability`, which checked them under both runtimes.
- [x] 5.3 Add a "Logs" row to `monitoring/grafana/dashboards/fiszki.json`, built against live Loki data: log
  volume by level, and the most recent records for the selected application. Verify by recreating the stack from
  scratch (`down -v`, `up -d`), running the browser tests against `test-mode.sh`, and checking that the panels
  show the run's logs without signing in (spec requirement "Dashboard shows the traffic of a test run").
  - Not recreated with `down -v`: that would have deleted the developer's stored metrics and traces. Instead Loki
    was added with `up -d` and Grafana restarted to load the dashboard. The browser tests ran against a test-mode
    website sending to the stack (`FISZKI_BASE_URL`, Release build on a spare port, since port 5000 is held by the
    macOS AirPlay Receiver here): 54 passed, 1 skipped. The *Logs* row showed the run's records for
    `fiszki-website-test` (log volume by level, and the latest records with their fields and `event_name`),
    without signing in; checked with a Playwright screenshot. The run wrote few records because the events of
    each area come with `add-application-logging`.
- [x] 5.4 Stop the stack, keep the website running with the `http-telemetry` profile, and use it for a minute:
  pages load, a flashcard can be created and no error is shown (spec requirement "Applications keep working
  without the stack"). Verify by noting the result in this task.
  - The developer's stack was kept running, so the website was started instead in test mode with both the
    trace and the logs endpoint on a port nothing listens on, which is what the application sees when the stack
    is down. Pages answered in milliseconds after warm-up, and the FlashcardCreation, Login and FlashcardGeneration
    browser tests against it passed (12 passed, 0 failed), flashcards created included. The website logged no
    error. The integration tests run with unreachable endpoints throughout (`LoggingWebApplicationFactory`).

## 6. Destination of the deployed applications and documentation

- [ ] 6.1 Check the Grafana Cloud destination once, with the user's logs write credentials. Run the website
  locally in the Production environment with `TestMode=true`, with `OTEL_EXPORTER_OTLP_LOGS_ENDPOINT` and
  `OTEL_EXPORTER_OTLP_LOGS_HEADERS` pointing to Grafana Cloud, and confirm that its startup logs arrive there
  under `fiszki-website` with `deployment.environment.name` `Production`. Settle the encoding of the credentials
  header, and stop the website and check that nothing else changes (spec scenario "Deployed application",
  design D10). Verify by recording in design D10 how the header must be written, without any value.
- [x] 6.2 Update `README.md` as in design D11:
  - "Local Monitoring": logs, the Logs view, moving between a trace and its logs, and exporting the logs
    endpoint when starting test mode by hand;
  - a paragraph on the deployed applications' logs that names Grafana Cloud and the two setting names, with no
    values;
  - in "Security & Privacy", the corrected "Audit Trail" claim.

  Verify the local steps work as written, and that the README contains no credential, endpoint value, plan or
  other configuration of the deployed applications.
  - Done. The local steps match what was checked in tasks 5.2 and 5.3. The new paragraph names Grafana Cloud and
    the two setting names only. Found and left as it was: an older paragraph of the README (OAuth keys) names the
    website's hosting plan; raised with the user.

## 7. Final checks

- [x] 7.1 Run `dotnet test` for `Fiszki.Tests`, `Fiszki.McpServer.Tests` and `Fiszki.ArchitectureTests`, and
  confirm that all pass. Confirm that `git diff --stat main -- .github/` is empty, that no `appsettings*.json`
  and neither `http` launch profile contains an OTLP logs endpoint, and that `grep -rn "Console.Write"`
  finds none in `Components`, `Program.cs` or `Fiszki.Services/Services`.
  - Fiszki.Tests 485 passed, Fiszki.McpServer.Tests 61 passed, Fiszki.ArchitectureTests 19 passed; `.github/` unchanged; the logs endpoint is only in the `http-telemetry` profiles and `test-mode.sh`, and `http` is still the first profile of both hosts; no `Console.Write` left in those places.

## Workflow follow-up

- This change goes into one pull request with `add-application-logging`, whose tasks start after group 3 of this
  change.
- After the merge, set the logs endpoint and credentials on each deployed application, restart it and check that
  its logs arrive in Grafana Cloud (design, Migration Plan).
- Archive this change before `add-application-logging`, since both change the `observability` spec. When
  archiving, update the Purpose of `openspec/specs/observability/spec.md` to cover logs and the deployed
  applications' log destination.
- As the last step of the archive, run the wiki ingest in its "After archive" mode.
