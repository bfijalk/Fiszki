# Design

## Context

- **Login today.** `Components/Pages/Login.razor` calls `IUserService.LoginAsync` (BCrypt check, email
  compared ignoring case, inactive accounts refused) and then stores the user in
  `CustomAuthStateProvider`. That provider is a scoped object, one per Blazor circuit, so the login
  lives only in that connection. Nothing is written to the browser.
- **Cookie setup.** `Program.cs` registers cookie authentication as the default scheme (login path
  `/login`, 7 days) and runs the authentication and authorization middleware, but no code signs anyone
  in with it. Whatever challenge behavior the protected pages have today comes from this default scheme.
- **Rendering.** `Components/Routes.razor` carries `@rendermode InteractiveServer`, so every page is
  interactive. An interactive page runs over a SignalR connection and cannot set a cookie.
- **No HTTP API.** The app has no controllers or minimal-API endpoints. Pages call services directly.
- **Data.** `FiszkiDbContext` on PostgreSQL. In test mode it uses the in-memory provider with seeded
  users (`TestDataSeeder`: `test@example.com`, `admin@example.com`, `demo@example.com` and others).
- **Deployment.** GitHub Actions deploys to the Azure Web App `Fiszki` on a push to `main`. No step runs
  migrations. The app runs as one instance.
- **The other side.** The MCP server (change `add-mcp-server`) will be a separate app. It validates the
  tokens issued here and decides per call what the user may read.

See proposal.md for the motivation and the specs for the required behavior.

## Goals / Non-Goals

**Goals:**
- Standard OAuth 2.1 as the MCP authorization specification expects, so that common MCP hosts connect
  without custom code on their side.
- Reuse the user store and `IUserService.LoginAsync`, so the OAuth sign-in follows exactly the same
  credential rules as the Login page.
- Leave the existing web app login and page protection unchanged.

**Non-Goals:**
- Moving the web app's own login to cookies. That would fix "reload logs you out", but it touches every
  login flow and functional test, and it is a change of its own.
- OpenID Connect for third parties (ID tokens, userinfo), MFA, password reset, account settings.
- An admin screen for OAuth clients. Clients register themselves; a misbehaving client is removed in the
  database.

## Decisions

### D1: OpenIddict as the authorization server, inside the web app

The web app hosts the OAuth endpoints with OpenIddict (server and ASP.NET Core integration) and its EF
Core stores.

Alternatives:
- **Duende IdentityServer:** needs a commercial licence.
- **An external identity provider (Entra ID, Auth0):** the accounts live in Fiszki's own `users`
  table, so users would have to be moved or linked, and the password check would leave the app.
- **Writing OAuth by hand:** too easy to get a security detail wrong.

The authorization server lives in the web app and not in the MCP server because it needs the sign-in
pages, which are web UI, and because a later API can reuse it.

### D2: OpenIddict stores in `FiszkiDbContext`

`FiszkiDbContext` gets the OpenIddict entity sets (applications, authorizations, scopes, tokens) through
the OpenIddict EF Core integration. A migration adds the four tables. No existing table changes. In
test mode the same stores run on the in-memory provider. The applications' `ClientId` column is widened
from OpenIddict's 100 characters to 400 (`FiszkiDbContext.ClientIdMaxLength`), because a client id is the
URL of a metadata document; the resolver refuses longer URLs. As with the previous migration, an
idempotent SQL script for applying it by hand sits in `docs/migrations`.

Alternative: a separate database context and schema. That means a second migration history and a second
connection setup for no gain at this size.

### D3: A separate, non-default cookie scheme for the OAuth sign-in

A second cookie scheme, `FiszkiOAuth`, carries the user from the sign-in page to the authorization
endpoint. Its cookie is HTTP-only, `Secure`, `SameSite=Lax` and lasts 10 minutes. It is not the default
scheme, and the existing default cookie registration keeps its settings, so the protected Blazor pages
behave as today. The authorization endpoint authenticates only with `FiszkiOAuth`, which is why a web
app login does not skip the OAuth sign-in (see spec "Authorization sign-in is separate from the web app
login").

Alternative: reuse the default cookie scheme. That would change how the existing pages are challenged
and would make the web app and OAuth sessions leak into each other.

### D4: Sign-in and consent as static server-rendered Razor components

The pages `/oauth/signin` and `/oauth/consent` are Razor components marked
`[ExcludeFromInteractiveRouting]`. They post plain HTML forms with antiforgery tokens and use
`HttpContext` to set the `FiszkiOAuth` cookie. To allow this, the render mode moves from the directive in
`Routes.razor` to `App.razor`: `Routes` and `HeadOutlet` render interactively unless the page excludes
itself. This is the pattern of the ASP.NET Core Blazor Identity template. Every existing page stays
interactive. The two pages use Bootstrap markup because interactive MudBlazor components do not work
without interactivity.

The Connected apps page is a normal interactive page, protected like the others, and reads the user id
from the claims like the Flashcards page does.

Alternatives:
- **Razor Pages:** isolated from Blazor routing, but adds a second UI technology.
- **Minimal API endpoints returning HTML:** hand-written markup and no layout.

### D5: Clients identified by Client ID Metadata Documents only

Decided on 2026-12-03 after the spike (findings below): clients identify themselves with a Client ID
Metadata Document (CIMD). There is no registration endpoint and no dynamic client registration.

**Metadata.** The server metadata states `client_id_metadata_document_supported: true` and
`token_endpoint_auth_methods_supported: ["none"]`. Claude needs both values to pick CIMD.

**Resolving a client.** OpenIddict knows only clients stored in its applications table, and it ships no
CIMD support. A custom handler therefore runs on the authorization, token and revocation requests,
before OpenIddict's own client validation:
1. A client id that is not an `https://` address with a path is left to OpenIddict. Only clients
   pre-registered from configuration (`OAuth:PreRegisteredClients`, used in Development and Test) exist
   under such ids.
2. Otherwise `ClientMetadataDocumentResolver` returns the document from the memory cache or fetches it
   (rules below) and validates it: `client_id` equals the address exactly, `client_name` is 1 to 100
   characters, `redirect_uris` is a non-empty list where every entry is HTTPS or HTTP loopback. Any
   declared `token_endpoint_auth_method` is ignored: the client is always public.
3. The handler creates or updates the OpenIddict application with that client id: public client type,
   display name, redirect addresses, and permissions for the authorization, token and revocation
   endpoints, the code and refresh grants, the code response type and the three scopes. The rest of
   OpenIddict (consent, authorizations, tokens) then works unchanged, and the Connected apps page can show
   the name.
4. A failure ends the request with an error page (authorization) or `invalid_client` (token, revocation)
   and never redirects to an address from an unvalidated document.

**Extension points in OpenIddict 7.9.0 (task 1.1).** Authorization, token and revocation requests all
validate the client in the shared `ProcessAuthenticationContext` pipeline: the authorization endpoint
reaches it through `OpenIddictServerHandlers.Authentication.ValidateAuthentication`, which runs right
after `ValidateClientIdParameter`. The resolution handler is therefore one scoped handler for
`ProcessAuthenticationContext`, ordered just before `OpenIddictServerHandlers.ValidateClientId`
(`ValidateClientId.Descriptor.Order - 1000`). The authorization endpoint checks the redirect address
later in the same request with `OpenIddictServerHandlers.Authentication.ValidateClientRedirectUri`
(`ValidateAuthorizationRequestContext`). That handler is removed with `RemoveEventHandler` and the
loopback-aware handler is added with the same order. The token endpoint's
`OpenIddictServerHandlers.Exchange.ValidateRedirectUri` only compares the token request with the address
stored in the code, so it stays unchanged. Pushed authorization requests are not enabled, so
`ValidatePushedClientRedirectUri` does not matter.

**Fetching.** One named `HttpClient` with a `SocketsHttpHandler` whose `ConnectCallback` resolves the
host and refuses private, loopback, link-local, unique-local and multicast addresses at connect time, so
DNS rebinding cannot bypass the check. `AllowAutoRedirect = false`, HTTPS only, 5-second timeout, body
read stops at 5 KB. The memory cache keeps a document for its `Cache-Control: max-age`, at most 24
hours, and 1 hour without the header; `no-store` or `no-cache` means it is not kept, as the spec
requires ("less when its caching headers say so"). A failed fetch is cached for 1 minute, so a broken
client cannot make us fetch on every request. The client id must also have the form the CIMD draft
requires (HTTPS, a path, no user information, fragment or dot segments) and fit the 400-character
column. In the Test environment the handler's network check is
replaced by a stub `HttpMessageHandler`, so integration tests serve documents without a network.

**Loopback redirects.** OpenIddict compares redirect addresses exactly. Its built-in client redirect
validation is replaced by a handler that compares exactly, but ignores the port when both the declared
and the requested address are `http://localhost`, `http://127.0.0.1` or `http://[::1]` (RFC 8252 section
7.3). Claude Code needs this, because it declares `http://localhost/callback` and uses a random port.

**Abuse.** Anyone can publish a document with any name. The consent page therefore shows the name as not
verified, the domain that serves the document (proven by the fetch), the return host, and a warning for
loopback-only clients (spec "Consent page", "Warning for loopback-only clients"). Every new client
address creates a row in the applications table, so the ASP.NET Core rate limiter caps the authorization
endpoint at 30 requests per minute per address. Authorization requests come from the user's browser, so
this limit does not group all Claude users together, unlike a limit on a registration endpoint called
from Anthropic's servers.

Alternatives considered (see the spike findings):
- **Dynamic client registration only (the first version of this decision):** deprecated by MCP
  2026-07-28. VS Code documents only CIMD. Claude registers a new client on every connection, and all its
  registrations come from one address range, so a per-address limit would block it.
- **CIMD plus a DCR fallback:** most compatible, but two mechanisms to write and secure for clients we do
  not target.

#### Spike findings (tasks 1.1 to 1.3, 2026-12-03)

- **MCP specification.** Revision 2026-07-28 marks Dynamic Client Registration as deprecated and says
  clients and authorization servers SHOULD support Client ID Metadata Documents. Clients try
  pre-registration first, then CIMD when the server metadata has
  `client_id_metadata_document_supported: true`, then DCR.
- **Claude (claude.ai, Desktop, mobile).** Supports CIMD and DCR. Uses CIMD only when the metadata
  advertises `client_id_metadata_document_supported: true` and `none` in
  `token_endpoint_auth_methods_supported`, otherwise DCR. With DCR it registers a new client on every
  fresh connection. Redirect address `https://claude.ai/api/mcp/auth_callback`. All its traffic comes from
  Anthropic's egress range `160.79.104.0/21`, so a per-address registration limit counts every Claude
  user together. It adds `offline_access` when the server lists it. Discovery through RFC 8414 or OpenID
  Connect discovery both work. It needs `invalid_grant` for dead refresh tokens and form-encoded token
  requests, and allows 10 seconds per OAuth endpoint.
- **Claude Code.** Uses its own CIMD (`https://claude.ai/oauth/claude-code-client-metadata`) with a
  loopback redirect on a random port, declared as `http://localhost/callback` and
  `http://127.0.0.1/callback`. The server must match loopback redirects ignoring the port (RFC 8252
  section 7.3).
- **VS Code.** Its documentation names, in order, an explicitly configured client id, a saved
  registration, then CIMD with client id `https://vscode.dev/oauth/client-metadata.json` and redirect
  addresses `http://127.0.0.1:33418/` and `https://vscode.dev/redirect`. DCR is mentioned only as an option
  for servers without CIMD. VS Code renders MCP Apps (experimental, inline only).
- **OpenIddict.** The current stable line is 7.x (7.10.0 released 2026-11-29, 7.9.0 on 2026-11-14); 8.0
  is in preview. No release ships a registration endpoint or CIMD support, so either one is our own
  code. RFC 8707 resource validation is built in (see D6).
- **MCP Inspector.** It starts from an MCP server's address and discovers the authorization server
  through protected resource metadata, so it cannot drive this change alone, before the MCP server
  exists. The flow in task 1.1 is therefore checked with a scripted HTTP client.

Decision: CIMD only (D5). OpenIddict 7.9.0 is used rather than 7.10.0, which was only days old at
the time of the decision.

### D6: Tokens

- **Authorization code flow only**, PKCE with S256 required (`RequireProofKeyForCodeExchange`), the
  `plain` method disabled. No implicit, password or client-credentials grant.
- **Access tokens** are JWTs that are signed but not encrypted (`DisableAccessTokenEncryption`). The MCP
  server can then validate them with standard JWT bearer validation against the published signing keys,
  without depending on OpenIddict. Claims: `sub` = user id, `scope`, `aud` = resource, `client_id`. No
  email. The lifetime is 15 minutes, which also bounds how long access survives a disconnect, because
  self-contained tokens cannot be recalled.
- **Audience.** The configuration `OAuth:Resources` lists accepted resource addresses; today only the
  MCP server's. A `resource` parameter outside the list gets `invalid_target`, and a missing one gets the
  MCP server. Spike result (task 1.3): OpenIddict 7 validates the `resource` parameter of authorization
  requests itself against `options.RegisterResources(...)`, so the built-in check is used and no event
  handler is needed. The authorization handler stamps the granted resource on the principal with
  `SetResources`, which becomes the access token's `aud`. Self-registered clients get no per-client
  resource permissions, so the server is configured with `IgnoreResourcePermissions()` and the global
  `RegisterResources` list is the only gate.
- **Refresh tokens** last 30 days and rotate on every use (OpenIddict's default rolling refresh). The
  token request handler reloads the user on every refresh and refuses inactive users. OpenIddict by
  default still accepts a used refresh token for 30 seconds, for clients that refresh twice at the same
  time. The spec requires the old token to fail at once, so the reuse leeway is set to zero. If a host
  turns out to refresh concurrently and loses its connection, the leeway and the spec scenario
  "Rotation" are revisited together.
- **Signing and encryption keys:** ephemeral keys in Development and in test mode (a local restart that
  drops tokens is harmless). In production the keys are loaded straight into memory (`OAuthKeys`): an RSA
  private key of at least 2048 bits in PEM, or that PEM in base64 (`OAuth:SigningKey`), and a 256-bit
  symmetric key in base64 (`OAuth:EncryptionKey`). A test signature at startup proves the key works on
  the host. The keys must survive restarts, otherwise every token becomes invalid on a restart.
  The first version loaded PFX certificates (`OAuth:SigningCertificate`, `OAuth:EncryptionCertificate`).
  On 2026-12-03 that took production down: Windows App Service on the Free (F1) plan has no user profile,
  so importing a PFX private key failed with "The system cannot find the file specified" even with
  `EphemeralKeySet`, and the app refused to start (HTTP 500.30). `WEBSITE_LOAD_USER_PROFILE=1` needs the
  Basic plan, and the plan stays Free, so the certificates were replaced by keys in memory.
- **OAuth never takes the website down** (spec "OAuth problems do not take the website down"). When the
  production keys are missing or unusable, startup logs the reason (never key material), gives OpenIddict
  throwaway keys so it can start (an in-memory RSA signing key, which OpenIddict requires, and a random
  symmetric encryption key), and `UseOAuthAvailability` answers 503 on every OAuth address before
  OpenIddict sees the request. This replaces the earlier fail-fast at startup, which turned a
  configuration mistake into a full outage.

### D7: Consent stored as a permanent authorization

Allow creates a permanent OpenIddict authorization for the user and client with the granted scopes.
Later requests with the same scopes or fewer reuse it and skip the consent page. A new scope means a new
consent. Deny creates nothing. The Connected apps page lists these authorizations, and Disconnect
revokes the authorization and its tokens (`IOpenIddictAuthorizationManager.TryRevokeAsync` plus
revoking the tokens tied to it). The page talks to a small service, `IConnectedAppsService`
(list and revoke by user id), so the page does not use OpenIddict directly and the ownership check sits
in one place.

### D8: Failed sign-in limit in the service layer, in memory

A singleton `LoginAttemptLimiter` keeps the failures per normalized email in memory, with an injectable
`TimeProvider` for tests. `UserService.LoginAsync` asks it before checking the password and refuses a
blocked email with a new `TooManyAttemptsException`. It records a failure for an unknown email, a wrong
password or an inactive account, and clears the count on success. Both the Login page and the OAuth
sign-in page call `LoginAsync`, so they share the limit. The Login page catches the new exception and
shows the blocking message. Without that catch, the existing generic handler would show "Unexpected
error".

Alternatives:
- **ASP.NET Core rate limiting per IP address:** it cannot see the Blazor login, which travels over the
  SignalR connection and not as an HTTP request.
- **Counters in the `users` table:** survive restarts, but need a migration and do not cover unknown
  emails, which the spec requires.

### D9: Configuration

| Key | Meaning |
|---|---|
| `OAuth:Issuer` | Public base address of the web app (for example `https://fiszki.azurewebsites.net/`) |
| `OAuth:Resources` | Accepted resource addresses; the MCP server's `/mcp` address (production: `https://fiszki-mcp.azurewebsites.net/mcp`, see change `add-mcp-server` D10) |
| `OAuth:SigningKey` | Production RSA private key (2048 bits or more) in PEM, or the PEM in base64 |
| `OAuth:EncryptionKey` | Production 256-bit key in base64 |
| `OAuth:PreRegisteredClients` | Plain client ids with their redirect addresses; empty in production, a loopback test client in Development and Test |

## Risks / Trade-offs

- [Fetching a URL that a stranger chose is a server-side request forgery risk] → The connect-time
  address check, no redirects, HTTPS only, 5 seconds and 5 KB limits (D5), and unit tests that cover each
  refusal, including a host name that resolves to a private address.
- [The client resolution and loopback redirect handlers replace parts of OpenIddict's own validation] →
  Keep both handlers small, insert them at documented points of the OpenIddict event pipeline, and test
  the refusal paths (mismatched `client_id`, undeclared redirect, plain HTTP to another host) through the
  real endpoints.
- [Each new client address adds a row to the applications table] → The authorization endpoint rate
  limit bounds the growth. Removing clients that never got an authorization is a possible follow-up.
- [A client that supports only dynamic client registration cannot connect] → Accepted: the target hosts
  use CIMD and the MCP specification deprecated DCR.
- [Moving the render mode to `App.razor` could change how existing pages render] → The change follows
  the Identity template. The full functional test suite runs after task group 4, before any OAuth page
  is built on it.
- [The in-memory limiter resets on restart and is per instance] → Accepted: the app runs as one
  instance, and a restart only gives an attacker a fresh 5 attempts. Revisit if the app scales out.
- [An attacker can block a victim's email for 15 minutes] → Accepted trade-off of any per-account
  limit. The block is short and does not grow.
- [The password policy stays weak ("a12" passes)] → Out of scope here. The limit makes guessing slower,
  not impossible; the wiki page on credential rules already records the weakness.
- [Access survives a disconnect for up to 15 minutes] → The short access token lifetime bounds it. The
  spec states the bound.
- [Production keys are lost or rotated by mistake] → Load them from configuration, never generate them
  at startup in production, and document rotation in the README.
- [Key loading behaves differently on the hosting platform than in tests (the 2026-12-03 outage)] → Keys
  load in memory without platform key stores, a test signature runs at startup, and a failure only switches
  OAuth off (503) instead of stopping the website.
- [Migrations are not part of the deploy] → The migration plan applies the migration by hand before the
  deploy, as with earlier migrations.
- [Azure ends TLS in front of the app; on a Linux Web App without forwarded headers every request looks
  like plain HTTP, and OpenIddict and the `/oauth` pages refuse it] → The README names the setting
  (`ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`) and the check after the first deploy: the discovery
  document must answer over HTTPS.
- [Token entries are never pruned, and rolling refresh tokens add rows on every refresh] → Accepted for
  now at Fiszki's scale; OpenIddict's pruning (for example with its Quartz integration) is a follow-up.

## Migration Plan

1. Apply the OpenIddict migration to the production database before the deploy. It only adds tables.
2. Put the production keys (`OAuth:SigningKey`, `OAuth:EncryptionKey`) and the other `OAuth:*` settings into
   the Azure Web App configuration.
3. Deploy the web app. Existing users and the login page work as before, apart from the new failed-attempt
   limit.
4. Rollback: deploy the previous build. The new tables can stay, because the old build does not read
   them, or be dropped with the migration's `Down`.

## Open Questions

- Which discovery path VS Code requests first. Claude accepts both RFC 8414 and OpenID Connect discovery,
  and both are served, so the answer changes nothing to build. Task 9.1 and the host checks in change
  `add-mcp-server` will show it.
