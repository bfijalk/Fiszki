# Tasks

## 1. Spike: confirm the protocol details with real clients

- [x] 1.1 Confirm in OpenIddict 7.9.0 the two extension points design D5 needs: a handler that runs before client validation on authorization, token and revocation requests and can create the application, and the replacement of the built-in client redirect address validation; verify by naming the handler descriptors and their order in design.md D5
- [x] 1.2 Check which client registration (RFC 7591 or Client ID Metadata Documents), which discovery path and whether the `resource` parameter is used by claude.ai, Claude Desktop and VS Code; verify by recording the findings in design.md (D5, D6, Open Questions) and, if any target host supports only CIMD, by updating D5 and these tasks before group 2 starts
- [x] 1.3 Confirm how OpenIddict handles RFC 8707 resource indicators and choose built-in support or an event handler; verify by recording the choice in design.md D6

## 2. Data model and OpenIddict setup

- [x] 2.1 Add the OpenIddict 7.9.0 EF Core package to `Fiszki.Database` and the OpenIddict 7.9.0 ASP.NET Core package to the web app, and register the OpenIddict entity sets on `FiszkiDbContext`; verify `dotnet build` of `Fiszki.sln` succeeds
- [x] 2.2 Add an EF Core migration that creates only the four OpenIddict tables and update the model snapshot; verify `Up` creates them, `Down` drops them and the app starts against a local PostgreSQL
- [x] 2.3 Register the OpenIddict core and server in `Program.cs` as in design D5 and D6 (authorization, token, revocation and discovery endpoints, no registration endpoint, code and refresh grants only, PKCE required with `plain` disabled, the three scopes, `RegisterResources` from `OAuth:Resources` with `IgnoreResourcePermissions`, 15-minute access tokens without encryption, 30-day rolling refresh tokens, keys per environment, `client_id_metadata_document_supported: true` and `none` as the only token endpoint authentication method in the metadata) and bind `OAuth:*` options; make `Program` visible to tests (`public partial class Program`)
- [x] 2.4 Add `Microsoft.AspNetCore.Mvc.Testing` to `Fiszki.Tests` with a test-mode `WebApplicationFactory`; verify an integration test that the server metadata matches the spec scenario "A host discovers the server"

## 3. Failed sign-in limit

- [x] 3.1 Implement the singleton `LoginAttemptLimiter` with an injectable `TimeProvider` and the `TooManyAttemptsException`, and call it from `UserService.LoginAsync` as in design D8; verify unit tests for every scenario of the `login-throttling` spec (fifth failure blocks, letter case ignored, correct password refused while blocked, block ends after 15 minutes, failures outside the window, unknown email, reset after success, other emails unaffected)
- [x] 3.2 Catch `TooManyAttemptsException` on the Login page and show "Too many failed sign-in attempts. Try again in 15 minutes." with a `data-testid`; verify a functional scenario that uses a unique email per run, so seeded users are never blocked, and list the new selector in `docs/TEST_SELECTORS.md`

## 4. Per-page render mode

- [x] 4.1 Move the render mode from `Components/Routes.razor` to `Components/App.razor`, so `Routes` and `HeadOutlet` are interactive unless the page is marked `[ExcludeFromInteractiveRouting]` (design D4); verify the full functional test suite passes unchanged

## 5. Clients from metadata documents

- [x] 5.1 Implement `ClientMetadataDocumentResolver` as in design D5 (HTTPS only, connect-time refusal of private, loopback, link-local, unique-local and multicast addresses, no redirects, 5 seconds, 5 KB, validation of `client_id`, `client_name` and `redirect_uris`, cache by `max-age` up to 24 hours, 1 hour by default, not at all with `no-store`, failures cached for 1 minute); verify unit tests for a valid document, a mismatched `client_id`, a missing name, missing redirect addresses, a plain HTTP redirect address to another host, a host name resolving to a private address, a redirect response, a body over 5 KB, a timeout and cache reuse
- [x] 5.2 Add the client resolution handler that creates or updates the OpenIddict application from a document before client validation, and load pre-registered clients from `OAuth:PreRegisteredClients` (design D5); verify integration tests with a stub document handler that a valid document leads to the sign-in page, a mismatched document and an unknown plain client id give an error page without a redirect, a token request from a document client succeeds, and a changed document updates the redirect addresses
- [x] 5.3 Replace the built-in client redirect validation with the loopback-aware handler (exact match, port ignored only for `localhost`, `127.0.0.1` and `[::1]` over HTTP); verify integration tests for the spec scenarios "Loopback on another port", "Plain HTTP to another host refused" and "Undeclared redirect address", and that a different port on an HTTPS address is refused
- [x] 5.4 Add the ASP.NET Core rate limiter to the authorization endpoint at 30 requests per minute per address; verify an integration test that the 31st request is refused and fetches no document

## 6. Sign-in, consent and tokens

- [x] 6.1 Add the `FiszkiOAuth` cookie scheme (design D3) and the static `/oauth/signin` page with antiforgery that calls `IUserService.LoginAsync` and shows the wrong-credentials and blocking messages; verify integration tests for correct credentials, identical messages for a wrong password and an unknown email, a refused inactive account and a 10-minute cookie
- [x] 6.2 Handle the authorization endpoint: require a `FiszkiOAuth` sign-in (redirect to `/oauth/signin` and back), check scopes and the resource, and issue a code directly when a permanent authorization already covers the scopes; verify integration tests for the PKCE, supported scopes, audience and remembered consent scenarios
- [x] 6.3 Build the static `/oauth/consent` page (app name marked as not verified, the domain that serves the metadata document, the return host, the loopback-only warning, scopes in plain words, data-sharing statement, Allow and Deny) and store a permanent authorization on Allow (design D7); verify integration tests for the spec scenarios "Allow", "Deny", "What the page names" and "Desktop tool"
- [x] 6.4 Handle the token endpoint: code exchange and refresh that reload the user, refuse inactive users and revoked authorizations, and issue tokens with `sub`, `scope` and `aud` and no email; verify integration tests for token content and 15-minute lifetime, refresh rotation, revoked authorization, inactive account, wrong verifier, a reused code and the revocation endpoint
- [x] 6.5 Verify with a functional scenario that logging into the web app does not skip the OAuth sign-in and that the OAuth sign-in does not log into the web app
- [x] 6.6 Pre-register a test OAuth client with a loopback redirect address in the Test configuration and add page objects and steps for the authorization flow; verify a functional scenario that goes sign-in, consent, redirect with a code and exchanges the code for a token, and list the new selectors in `docs/TEST_SELECTORS.md`

## 7. Connected apps

- [x] 7.1 Implement `IConnectedAppsService` (list with name, metadata document domain, scopes and date, and revoke, by user id) on top of the OpenIddict managers (design D7); verify unit tests that a user sees only their own authorizations, that revoking revokes the authorization and its tokens, and that another user's id changes nothing
- [x] 7.2 Build the interactive `/connected-apps` page (protected, list with name, domain, access in plain words and date, empty message, Disconnect with confirmation) with `data-testid`s; verify functional scenarios for the empty state, an app listed after authorization, cancelling, and confirming a disconnect after which the refresh token is refused, and list the selectors in `docs/TEST_SELECTORS.md`
- [x] 7.3 Add the "Connected apps" menu item after Leaderboard in `Components/Layout/NavMenu.razor` and move the separator below it; verify the updated order in `Fiszki.FunctionalTests/Features/Navigation.feature` and the `site-navigation` scenarios pass

## 8. Configuration and transport security

- [x] 8.1 Add `OAuth:*` placeholders without secrets to `appsettings.json`, the pre-registered development client to `appsettings.Development.json` and `appsettings.Test.json`, and document the settings, the outbound HTTPS fetches, the production certificates and their rotation, and the manual migration step in `README.md`; verify the app starts in Development and in test mode with ephemeral keys, and refuses to start in Production without certificates
- [x] 8.2 Keep OpenIddict's transport security on everywhere except Development and Test; verify an integration test in a non-development environment that a plain HTTP request to the token endpoint is refused

## 9. Integration check

- [x] 9.1 Run the whole unit and functional test suites and a scripted end-to-end HTTP run against the local app with the pre-registered development client (sign-in, consent, token, refresh, disconnect); verify all pass and record the run in the pull request description. The metadata document path with real hosts is checked in change `add-mcp-server` (task 7.3), because the hosts start from the MCP server's address.

## 10. Hotfix after the first deploy (2026-12-03)

- [x] 10.1 Replace the PFX certificates with keys loaded in memory (`OAuth:SigningKey` RSA PEM, `OAuth:EncryptionKey` 256-bit base64) with a test signature at startup (design D6); verify unit tests for raw and base64 PEM, a stable key id, missing settings, a public key only, a short RSA key, broken values and messages without key material, and that the production-like integration tests issue and publish the RSA key
- [x] 10.2 Keep the website up when the keys are missing or unusable: log the reason, start OpenIddict with throwaway keys and answer 503 on every OAuth address (spec "OAuth problems do not take the website down"); verify integration tests with missing and with broken keys that the home page is served, protected pages still redirect to `/login`, and the metadata, key set, authorization, token, sign-in and consent addresses answer 503
- [x] 10.3 Update the README with the key generation commands and the settings that replace the certificates; verify the commands produce keys the app loads

## Workflow follow-up

- Apply the migration to the production database and set the `OAuth:*` configuration in Azure before merging to `main`.
- Merging to `main` deploys automatically. Set `OAuth:SigningKey` and `OAuth:EncryptionKey` first; without them the website runs but OAuth answers 503. On a Linux Web App also set `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`.
- After the first deploy, open `https://<app>/.well-known/oauth-authorization-server` and check that it answers with the metadata.
- Archive the change after review; the archive ends with `wiki-ingest` as configured in `openspec/config.yaml`.
