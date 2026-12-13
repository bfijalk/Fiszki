# Proposal

## Why

The planned MCP server (change `add-mcp-server`) must know which Fiszki user is calling it. MCP hosts
such as claude.ai, Claude Desktop and VS Code sign users in to a remote MCP server with OAuth 2.1, as
the MCP authorization specification defines. Fiszki has no tokens: its login lives only inside one
Blazor connection, so nothing outside the browser app can prove who the user is. This change makes the
Fiszki web app an OAuth authorization server that signs users in with their existing email and
password. The MCP server, and any later API, can then rely on the same accounts and the same rules.

## What Changes

- The Fiszki web app becomes an OAuth 2.1 authorization server: server metadata for discovery, an
  authorization endpoint (authorization code with PKCE, S256 only), a token endpoint, refresh tokens
  and revocation.
- MCP hosts identify themselves with a Client ID Metadata Document: the client id is an HTTPS address
  where the host publishes its name and redirect addresses, and Fiszki fetches that document safely.
  This is what the current MCP specification recommends and what Claude, Claude Code and VS Code use.
  There is no registration endpoint; dynamic client registration is deprecated in MCP and is not
  offered. Every client is public, without a secret. Redirect addresses must use HTTPS or point to the
  user's own machine (loopback, any port). A development client can be pre-registered in configuration
  for tests.
- An OAuth sign-in page asks for email and password and accepts the same accounts as the Login page,
  under the same rules. A consent page then shows the app's name, where it will send the user back,
  the requested access, and that the data will go to that app.
- Two read-only scopes: `leaderboard:read` and `flashcards:read`, plus `offline_access` for refresh
  tokens. No scope allows changing data.
- Access tokens are short-lived, signed tokens that only the MCP server accepts. They identify the user
  by the Fiszki user id and carry no email.
- Failed sign-ins are limited: after 5 failed attempts for one email within 15 minutes, that email
  cannot sign in for 15 minutes. The limit applies on the Login page and on the OAuth sign-in page.
- A new "Connected apps" page lists the apps the user has authorized and lets them disconnect one,
  which revokes its access. A "Connected apps" menu item for logged-in users follows Leaderboard.
- New database tables for OAuth clients, authorizations and tokens, with an EF Core migration.

Not changing: the web app's own login keeps working as today, inside the Blazor connection, so a reload
still logs the user out. There is no password reset, no multi-factor authentication, no role
management and no change to the password rules.

## Capabilities

### New Capabilities
- `oauth-authorization`: Fiszki as the OAuth 2.1 authorization server for MCP hosts: discovery, clients
  identified by metadata documents, sign-in and consent, PKCE, scopes, token lifetime and audience,
  refresh and revocation.
- `connected-apps`: the page where a logged-in user sees the apps they have authorized and disconnects
  them.
- `login-throttling`: the limit on failed sign-in attempts, shared by the Login page and the OAuth
  sign-in page.

### Modified Capabilities
- `site-navigation`: the logged-in group of the side menu gains "Connected apps" after Leaderboard, and
  the separator moves below it.

## Impact

- **Packages:** OpenIddict (server, ASP.NET Core integration, EF Core stores) in the web app and in
  `Fiszki.Database`.
- **Startup:** `Program.cs` registers the OpenIddict server and a second, non-default cookie scheme
  used only by the OAuth sign-in. The existing default cookie setup is kept as it is.
- **Rendering:** `Components/App.razor` and `Components/Routes.razor` choose the render mode per page,
  so the OAuth sign-in and consent pages can render without interactivity and set a cookie.
- **UI:** new OAuth sign-in and consent pages, a Connected apps page, and a menu item in
  `Components/Layout/NavMenu.razor`.
- **Services:** `UserService.LoginAsync` checks the new failed-attempt limiter. A new service lists and
  revokes a user's authorizations.
- **Database:** OpenIddict tables and a migration. The deployment pipeline does not run migrations, so
  the migration is applied by hand before the deploy, as with earlier migrations.
- **Network:** the web app makes outbound HTTPS requests to fetch client metadata documents (for
  example from `claude.ai` and `vscode.dev`).
- **Configuration:** issuer address, the list of accepted resources (the MCP server address),
  pre-registered development clients, and signing and encryption certificates for production on Azure.
- **Tests:** unit tests for the limiter, metadata document rules and the authorization flow;
  functional tests for the sign-in and consent pages, the Connected apps page, the menu order and the
  limit message.
- **Wiki:** the pages on authentication, login, credential rules and navigation go stale and are
  refreshed by `wiki-ingest` after this change is archived.
