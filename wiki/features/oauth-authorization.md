---
title: OAuth authorization for outside apps
type: feature
summary: How an outside app such as an MCP host (an AI assistant) gets access to a user's Fiszki data through the website's OAuth 2.1 authorization server - discovery, client metadata documents and their safe fetching, pre-registered clients, redirect rules, PKCE, the separate sign-in page, consent and remembered consent, scopes, token audience, content and lifetimes, refresh rotation, revocation, the request rate limit, HTTPS only and the 503 fallback.
tags: [oauth, oauth2, oauth-2-1, authorization-server, openiddict, mcp, mcp-host, ai-assistant, claude, vs-code, connect-app, client-id-metadata-document, cimd, client-metadata, pre-registered-client, redirect-uri, loopback, pkce, authorization-code, sign-in, consent, remembered-consent, scope, access-token, jwt, audience, resource, refresh-token, rotation, revocation, discovery, well-known, jwks, rate-limit, https, 503, ssrf, logging]
sources:
  - openspec/specs/oauth-authorization/spec.md
  - openspec/changes/archive/2026-12-13-add-oauth-authorization-server/design.md
  - Fiszki.FunctionalTests/Features/OAuthAuthorization.feature
  - Fiszki.FunctionalTests/Steps/OAuthSteps.cs
  - Fiszki.FunctionalTests/PageObjects/OAuthAuthorizationPage.cs
  - OAuth/Setup/OAuthServerSetup.cs
  - OAuth/OAuthPaths.cs
  - OAuth/OAuthOptions.cs
  - OAuth/OAuthKeys.cs
  - OAuth/OAuthSignIn.cs
  - OAuth/OAuthReturnUrl.cs
  - OAuth/OAuthScopeDescriptions.cs
  - OAuth/OAuthClientDescriptors.cs
  - OAuth/PreRegisteredClientsSeeder.cs
  - OAuth/Endpoints/AuthorizationEndpoint.cs
  - OAuth/Endpoints/TokenEndpoint.cs
  - OAuth/Handlers/AttachClientIdMetadataDocumentSupport.cs
  - OAuth/Handlers/ResolveMetadataDocumentClient.cs
  - OAuth/Handlers/ValidateClientRedirectUriAllowingLoopbackPorts.cs
  - OAuth/ClientMetadata/ClientMetadataDocumentResolver.cs
  - OAuth/ClientMetadata/ClientMetadataServiceCollectionExtensions.cs
  - OAuth/ClientMetadata/NetworkAddressPolicy.cs
  - OAuth/ClientMetadata/RedirectUriRules.cs
  - Components/Pages/OAuth/SignIn.razor
  - Components/Pages/OAuth/Consent.razor
  - Components/Layout/OAuthLayout.razor
  - Components/App.razor
  - Program.cs
  - appsettings.json
  - appsettings.Development.json
  - appsettings.Test.json
  - Fiszki.csproj
  - Fiszki.Database/Fiszki.Database.csproj
  - Fiszki.Database/FiszkiDbContext.cs
  - Fiszki.Services/Services/UserService.cs
  - Fiszki.Tests/Integration/OAuth/AuthorizationFlowTests.cs
  - Fiszki.Tests/Integration/OAuth/AuthorizationRateLimitTests.cs
  - Fiszki.Tests/Integration/OAuth/DiscoveryTests.cs
  - Fiszki.Tests/Integration/OAuth/MetadataDocumentClientTests.cs
  - Fiszki.Tests/Integration/OAuth/OAuthAvailabilityTests.cs
  - Fiszki.Tests/Integration/OAuth/OAuthFlow.cs
  - Fiszki.Tests/Integration/OAuth/OAuthPages.cs
  - Fiszki.Tests/Integration/OAuth/OAuthWebApplicationFactory.cs
  - Fiszki.Tests/Integration/OAuth/RedirectAddressTests.cs
  - Fiszki.Tests/Integration/OAuth/SignInPageTests.cs
  - Fiszki.Tests/Integration/OAuth/TokenEndpointTests.cs
  - Fiszki.Tests/Integration/OAuth/TransportSecurityTests.cs
  - Fiszki.Tests/OAuth/AddressRulesTests.cs
  - Fiszki.Tests/OAuth/ClientMetadataDocumentResolverTests.cs
  - Fiszki.Tests/OAuth/OAuthKeysTests.cs
  - OAuth/Handlers/LogOAuthErrorResponses.cs
  - Fiszki.Database/Migrations/20261223132210_InitialCreate.cs
  - docs/migrations/20261223132210_InitialCreate.sql
  - Fiszki.DatabaseTests/OpenIddictStoreTests.cs
verified_commit: 4ff449cb51120d79e1fba0f028fe9959aa465f9d
confidence: high
---

# OAuth authorization for outside apps

## Summary

The Fiszki website is an OAuth 2.1 authorization server (built on OpenIddict), so that an outside
app, typically an MCP host such as an AI assistant (Claude, Claude Code, VS Code), can read a user's
Fiszki data through the [[mcp-server]]. The app sends the user's browser to Fiszki; the user signs in
with their Fiszki email and password on a dedicated sign-in page and allows the app on a consent page.
The app then receives a code that it exchanges for a short-lived access token for the MCP server, plus a
refresh token when it asked to stay connected. The user can take the access away later on the
[[connected-apps]] page. Failed sign-ins count toward the [[login-throttling]] limit, shared with the
Login page.

## Business rules

For analysts. Each rule cites the requirement in `openspec/specs/oauth-authorization/spec.md`, a
scenario or a test. Security limits are named by their code constant; their values are deliberately not
repeated in this wiki.

### Discovery and clients

1. **Server metadata at the standard addresses.** `/.well-known/oauth-authorization-server` and
   `/.well-known/openid-configuration` both return the metadata: the authorization (`/connect/authorize`),
   token (`/connect/token`) and revocation (`/connect/revoke`) endpoints and **no** registration
   endpoint, the scopes `leaderboard:read`, `flashcards:read` and `offline_access`,
   `client_id_metadata_document_supported: true`, `none` as the only token endpoint authentication
   method, `S256` as the only PKCE method, and only the authorization code and refresh token grants.
   (`openspec/specs/oauth-authorization/spec.md`, requirement "Authorization server metadata";
   `Fiszki.Tests/Integration/OAuth/DiscoveryTests.cs` `AHostDiscoversTheServer`)
2. **Clients identify themselves with a metadata document; there is no registration.** The client id
   is an HTTPS address with a path, without user information, fragment or dot segments, and no longer
   than the database column (`FiszkiDbContext.ClientIdMaxLength`). Fiszki fetches the JSON document at
   that address and accepts the client only when the document's `client_id` equals the address exactly,
   it has a non-empty `client_name` (at most `ClientMetadataFetchOptions.MaxNameLength` characters), at
   least one redirect address, and every redirect address follows rule 6. Every client is public: a
   declared `token_endpoint_auth_method` is ignored and no client secret is ever used.
   (`openspec/specs/oauth-authorization/spec.md`, requirement "Clients identified by a metadata document";
   `Fiszki.Tests/OAuth/ClientMetadataDocumentResolverTests.cs` `ValidDocument_IsAccepted`,
   `MismatchedClientId_IsRefused`, `MissingName_IsRefused`, `TooLongName_IsRefused`,
   `MissingRedirectAddresses_AreRefused`, `ClientIdForm`;
   `Fiszki.Tests/Integration/OAuth/MetadataDocumentClientTests.cs` `ValidDocument_LeadsToTheSignInPage`,
   `MismatchedDocument_GivesAnErrorPageWithoutRedirect`)
3. **Safe fetching.** The document is fetched over HTTPS only. Fiszki never connects to a host that
   resolves to a non-public address (private, loopback, link-local, carrier-grade NAT, documentation,
   benchmarking, multicast and reserved ranges, IPv4 and IPv6): the check runs at connect time against
   every address the host resolves to, so one private address among public ones is enough to refuse, and
   DNS rebinding cannot get around it. Redirects are not followed (any answer other than HTTP 200 refuses
   the client), no cookies or proxy are used, and the fetch gives up after
   `ClientMetadataFetchOptions.Timeout` or once the body exceeds `MaxBytes`, whether the length is
   declared or not. (`openspec/specs/oauth-authorization/spec.md`, requirement
   "Safe fetching of metadata documents"; `Fiszki.Tests/OAuth/ClientMetadataDocumentResolverTests.cs`
   `HostResolvingToAPrivateAddress_IsNeverConnected`, `HostWithOnePrivateAddressAmongPublicOnes_IsRefused`,
   `RedirectResponse_IsNotFollowed`, `SlowServer_TimesOut`, and the two oversized-body tests;
   `Fiszki.Tests/OAuth/AddressRulesTests.cs` `OnlyPublicAddressesAreReachable`)
4. **Caching.** A valid document is kept in memory for its `Cache-Control: max-age`, at most
   `ClientMetadataFetchOptions.MaxCacheDuration`, for `DefaultCacheDuration` when it gives no max-age, and
   not at all with `no-store` or `no-cache`. A refusal is cached briefly (`FailureCacheDuration`), so a
   broken client cannot make Fiszki fetch on every request. When a changed document is fetched again,
   the stored name and redirect addresses follow it, and an address the document dropped is refused from
   then on. (`Fiszki.Tests/OAuth/ClientMetadataDocumentResolverTests.cs` `DocumentIsCached`,
   `NoStoreDocument_IsFetchedAgain`, `FailureIsCachedBriefly`;
   `Fiszki.Tests/Integration/OAuth/MetadataDocumentClientTests.cs` `ChangedDocument_UpdatesTheRedirectAddresses`)
5. **Pre-registered clients.** Any other client id is accepted only when the operator listed it in the
   configuration (`OAuthOptions` `PreRegisteredClients`). The committed Development and Test
   configurations list one loopback test client, `fiszki-test-client` ("Fiszki test client"), used by the
   browser tests; the committed base `appsettings.json` lists none. Any other plain client id is refused
   without a redirect. (`openspec/specs/oauth-authorization/spec.md`, requirement "Pre-registered clients";
   `Fiszki.Tests/Integration/OAuth/MetadataDocumentClientTests.cs` `UnknownPlainClientId_GivesAnErrorPageWithoutRedirect`,
   `PreRegisteredClient_LeadsToTheSignInPage`)
6. **Redirect address rules.** A client may declare only HTTPS addresses or plain HTTP to the user's own
   machine (`localhost`, `127.0.0.1`, `[::1]`), without a fragment; custom schemes such as `myapp://` are
   refused. The requested redirect address must equal a declared one exactly, except that a loopback
   address may use any port (desktop tools such as Claude Code pick a random port); the path and query
   must still match, and an HTTPS address on another port is refused.
   (`openspec/specs/oauth-authorization/spec.md`, requirement "Redirect address rules";
   `Fiszki.Tests/Integration/OAuth/RedirectAddressTests.cs` `LoopbackOnAnotherPort_IsAccepted`,
   `PlainHttpToAnotherHost_IsRefusedWithoutRedirect`, `UndeclaredRedirectAddress_IsRefusedWithoutRedirect`,
   `AnotherPortOnAnHttpsAddress_IsRefused`; `Fiszki.Tests/OAuth/AddressRulesTests.cs`
   `AllowedRedirectAddresses`, `LoopbackPortIsIgnored`, `HttpsAddressesMatchExactly`)
7. **What the spec's "error page" is.** When the client or its redirect address cannot be trusted,
   Fiszki answers the browser itself with OpenIddict's plain error response (HTTP 4xx naming the OAuth
   error, for example `invalid_client`) and never redirects; there is no styled error page. Errors after
   the redirect address is validated, such as `access_denied` after Deny, go back to the app on its
   redirect address. (`OAuth/Handlers/ResolveMetadataDocumentClient.cs` `HandleAsync`;
   `Fiszki.Tests/Integration/OAuth/OAuthFlow.cs` `ErrorOfAsync`)

### Authorization code with PKCE

8. **Code flow with S256 only.** A request without a PKCE code challenge, or with the method `plain`,
   gets `invalid_request` and no code. The token endpoint exchanges a code only with the matching code
   verifier and only once; otherwise it answers `invalid_grant`. No implicit, password or client
   credentials grant exists. (`openspec/specs/oauth-authorization/spec.md`, requirement
   "Authorization code with PKCE"; `Fiszki.Tests/Integration/OAuth/AuthorizationFlowTests.cs`
   `NoCodeChallenge_IsRefusedWithoutACode`, `PlainMethod_IsRefusedWithoutACode`;
   `Fiszki.Tests/Integration/OAuth/TokenEndpointTests.cs` `WrongVerifier_IsInvalidGrant`,
   `CodeUsedTwice_IsInvalidGrant`)

### Sign-in

9. **A Fiszki page with the same accounts and checks as the Login page.** `/oauth/signin` asks for email
   and password and calls the same service method as the Login page, so the same credential rules
   ([[credential-rules]]) and the same failed sign-in limit ([[login-throttling]]) apply. A wrong email,
   a wrong password and an inactive account all show "Invalid credentials" and set no cookie. While the
   email is blocked, the page shows `TooManyAttemptsException.UserMessage`. Empty fields or a text that is
   not an email address show "Enter your email and password." (the Login page shows "Unexpected error.
   Please try again." in that case). (`openspec/specs/oauth-authorization/spec.md`, requirement
   "Sign-in during authorization"; `Fiszki.Tests/Integration/OAuth/SignInPageTests.cs`
   `WrongPasswordAndUnknownEmail_GetTheSameMessage`, `InactiveAccount_IsRefused`; the validation message
   from code: `Components/Pages/OAuth/SignIn.razor` `SignInAsync`)
10. **Separate from the website login.** Signing in here sets only an OAuth sign-in cookie of its own,
    which lasts `OAuthSignIn.Lifetime` (fixed, not sliding); it does not log the user into the website,
    and being logged into the website does not skip this sign-in. The page says: "This sign-in only
    connects the app. It does not log you into the Fiszki website." (`openspec/specs/oauth-authorization/spec.md`,
    requirement "Authorization sign-in is separate from the web app login";
    `Fiszki.FunctionalTests/Features/OAuthAuthorization.feature`, scenario
    "Logging into the website does not skip the sign-in for an app"; `Fiszki.FunctionalTests/Features/OAuthAuthorization.feature`,
    scenario "Signing in for an app does not log into the website"; the cookie's flags and lifetime:
    `Fiszki.Tests/Integration/OAuth/SignInPageTests.cs` `SignInPageTests`, first test)
11. **The return address is locked to Fiszki.** The sign-in and consent pages send the user back only to
    Fiszki's own authorization endpoint (`/connect/authorize?...`). Any other `ReturnUrl` shows "This
    sign-in link is not valid. Start the connection again from the app." and no form, so the pages cannot
    be used as an open redirect. (`OAuth/OAuthReturnUrl.cs` `IsSafe`;
    `Fiszki.Tests/Integration/OAuth/SignInPageTests.cs` `AReturnAddressOutsideTheAuthorizationEndpoint_IsNotOffered`)
12. **A deactivated account loses its sign-in.** If the account was deactivated or removed after the
    sign-in, the next authorization request clears the sign-in cookie and asks to sign in again. Backed
    by: code only (`OAuth/Endpoints/AuthorizationEndpoint.cs` `ActiveUserIdAsync`).

### Consent

13. **What the consent page shows.** `/oauth/consent` shows the app's name with a "Not verified by
    Fiszki" badge ("The name above is chosen by the app itself."), "Published by" the host that serves
    the metadata document ("an app registered in this Fiszki installation" for a pre-registered client),
    "You will be sent back to" the return host ("(this computer)" is added for a loopback address),
    "Signed in as" the email, each requested scope in plain words, and that the data the app reads goes
    to that app and to the AI service behind it, that the app can never change or delete anything, and
    that it can be disconnected on the Connected apps page. The user chooses **Allow** or **Deny**.
    (`openspec/specs/oauth-authorization/spec.md`, requirement "Consent page";
    `Fiszki.Tests/Integration/OAuth/AuthorizationFlowTests.cs` `ConsentPage_NamesTheAppPublisherReturnHostScopesAndDataSharing`)
14. **Warning for loopback-only clients.** When every redirect address the client declared is a
    loopback address, the page also says: "This app runs on your own computer. Allow it only if you
    started this connection yourself just now." (`openspec/specs/oauth-authorization/spec.md`, requirement
    "Warning for loopback-only clients"; `Fiszki.Tests/Integration/OAuth/AuthorizationFlowTests.cs`
    `LoopbackOnlyClient_GetsTheWarning`)
15. **Allow and Deny.** Allow stores a permanent consent (an OpenIddict authorization for this user, app
    and the requested scopes) and sends the app a code with its `state`. Deny sends `access_denied` back
    to the app, issues no code and stores nothing. The form must carry a valid antiforgery token;
    without it the answer is HTTP 400 "The consent form expired. Start the connection again from the
    app." (`openspec/specs/oauth-authorization/spec.md`, requirement "Consent page";
    `Fiszki.Tests/Integration/OAuth/AuthorizationFlowTests.cs` `Allow_SendsACodeToTheApp`,
    `Deny_SendsAccessDeniedAndStoresNothing`, `ConsentWithoutAntiforgeryToken_IsRejected`;
    `Fiszki.FunctionalTests/Features/OAuthAuthorization.feature`, scenario
    "Connecting the test client gives it a code it can exchange for a token")
16. **Remembered consent.** A later authorization by the same app for the same scopes or fewer skips the
    consent page; a new scope asks again; after a disconnect the revoked consent no longer counts, so the
    page is shown again. A browser without the OAuth sign-in cookie still has to sign in; see
    Discrepancies for a browser that still has it. (`openspec/specs/oauth-authorization/spec.md`,
    requirement "Remembered consent"; `Fiszki.Tests/Integration/OAuth/AuthorizationFlowTests.cs`
    `RememberedConsent_SameOrFewerScopes_SkipTheConsentPage`, `RememberedConsent_NewScope_AsksAgain`,
    `RememberedConsent_StillRequiresSignIn`)
17. **`prompt=none`.** An app asking for no user interaction gets `login_required` when nobody is signed
    in and `consent_required` when there is no remembered consent. Backed by: code only
    (`OAuth/Endpoints/AuthorizationEndpoint.cs` `HandleAsync`).

### Scopes and tokens

18. **Three scopes, all read-only.** `leaderboard:read` ("Read the leaderboard (positions, points and
    masked emails)"), `flashcards:read` ("Read your flashcards") and `offline_access` (stay connected with
    a refresh token). No scope allows creating, changing or deleting data. Any other scope, `openid`
    included, gets `invalid_scope`: Fiszki is not an OpenID Connect provider and issues no ID tokens.
    Which tool needs which scope is decided by the MCP server, see [[mcp-server]].
    (`openspec/specs/oauth-authorization/spec.md`, requirement "Supported scopes";
    `Fiszki.Tests/Integration/OAuth/AuthorizationFlowTests.cs` `UnknownScope_IsRefusedWithInvalidScope`,
    `OpenIdScope_IsNotSupported`; texts: `OAuth/OAuthScopeDescriptions.cs` `Describe`)
19. **Audience.** Access tokens are issued only for a resource in the configured list (`OAuthOptions`
    `Resources`), which holds the MCP server's address. A request naming another resource gets
    `invalid_target`; a request naming none gets a token for the first configured resource, the MCP
    server. (`openspec/specs/oauth-authorization/spec.md`, requirement "Access token audience";
    `Fiszki.Tests/Integration/OAuth/AuthorizationFlowTests.cs` `UnknownResource_IsRefusedWithInvalidTarget`;
    `Fiszki.Tests/Integration/OAuth/TokenEndpointTests.cs` `NoResource_GetsATokenForTheMcpServer`)
20. **Access token content and lifetime.** The access token is a signed, not encrypted, JWT. Its subject
    (`sub`) is the Fiszki user id; it lists the granted scopes and the audience and contains no email and
    no name. It expires `OAuthServerSetup.AccessTokenLifetime` after issue. (`openspec/specs/oauth-authorization/spec.md`,
    requirement "Access token content and lifetime"; `Fiszki.Tests/Integration/OAuth/TokenEndpointTests.cs`
    `TokenEndpointTests`, first test)
21. **Refresh tokens rotate.** A refresh token is issued only with `offline_access` and is valid for
    `OAuthServerSetup.RefreshTokenLifetime`. Each use returns a new refresh token, and the used one fails
    at once (no grace period). A refresh is refused with `invalid_grant` when the consent was revoked
    (disconnect) or the account is inactive or gone: the user is loaded again on every code exchange and
    every refresh. (`openspec/specs/oauth-authorization/spec.md`, requirement "Refresh tokens";
    `Fiszki.Tests/Integration/OAuth/TokenEndpointTests.cs` `WithoutOfflineAccess_NoRefreshTokenIsIssued`,
    `RefreshToken_Rotates_AndTheOldOneIsDeadAtOnce`, `RevokedAuthorization_RefreshIsInvalidGrant`,
    `InactiveAccount_RefreshIsInvalidGrant`)
22. **Revocation by the client.** A client can revoke its own refresh token at `/connect/revoke`, after
    which it is refused. An access token cannot be recalled: it stays valid at the MCP server until it
    expires. (`openspec/specs/oauth-authorization/spec.md`, requirement "Token revocation by the client";
    `Fiszki.Tests/Integration/OAuth/TokenEndpointTests.cs` `ClientRevokesItsRefreshToken_ItIsNotAcceptedAgain`;
    `openspec/specs/connected-apps/spec.md`, requirement "Access ends after disconnect")

### Protections

23. **Authorization request rate limit.** One network address may send at most
    `OAuthServerSetup.AuthorizationRequestsPerMinute` authorization requests per minute (a fixed window,
    no queue). Further requests get HTTP 429 before any metadata document is fetched; other addresses are
    not affected. The limit exists because every new client address creates a database row. Only the
    authorization endpoint is limited. (`openspec/specs/oauth-authorization/spec.md`, requirement
    "Authorization request rate limit"; `Fiszki.Tests/Integration/OAuth/AuthorizationRateLimitTests.cs`
    `AnotherAddress_IsNotAffected` and the class's other test)
24. **HTTPS only.** Outside local development and test mode, OpenIddict refuses plain HTTP on its
    endpoints (no code, no token, never a redirect to the app), the `/oauth` pages answer HTTP 400 "This page is only
    available over HTTPS." (HTTPS redirection runs first and redirects when it knows the HTTPS port), and
    the OAuth sign-in cookie is marked Secure. (`openspec/specs/oauth-authorization/spec.md`, requirement
    "HTTPS only"; `Fiszki.Tests/Integration/OAuth/TransportSecurityTests.cs`
    `PlainHttpTokenRequest_IsRefusedAndIssuesNoToken`, `PlainHttpAuthorizationRequest_IsRefusedWithoutRedirect`,
    `PlainHttpSignInAndConsentPages_AreRefused`)
25. **OAuth problems do not take the website down.** Outside local development and test mode, the
    signing and encryption keys come from configuration. When they are missing or unusable, the website
    still starts and serves its pages, every OAuth address (`/connect/...`, `/oauth/...`, both metadata
    documents and the key set `/.well-known/jwks`) answers HTTP 503 "Connecting apps to Fiszki is
    temporarily unavailable." with a `Retry-After` header, and startup logs a critical message that names
    the setting without its value. (`openspec/specs/oauth-authorization/spec.md`, requirement
    "OAuth problems do not take the website down"; `Fiszki.Tests/Integration/OAuth/OAuthAvailabilityTests.cs`
    `OAuthAddresses_Answer503`, `TokenRequests_Answer503`, `TheWebsiteStillServesItsPages`;
    `Fiszki.Tests/OAuth/OAuthKeysTests.cs` `ErrorMessages_NeverContainKeyMaterial`, `MissingSettings_NameTheSetting`)

## User flow

1. The user adds Fiszki's MCP server to an MCP host. The host calls it, gets HTTP 401 pointing at the
   protected resource metadata, and learns from it that the Fiszki website is the authorization server
   (see [[mcp-server]]).
2. The host reads the server metadata and opens the user's browser at `/connect/authorize` with its
   client id (the address of its metadata document), redirect address, PKCE challenge, scopes, `state`
   and usually the `resource`.
3. Fiszki checks the rate limit, fetches and validates the metadata document, checks the redirect
   address, PKCE, scopes and resource.
4. Without a valid OAuth sign-in cookie, the browser goes to `/oauth/signin`. The user signs in and the
   browser returns to the authorization endpoint.
5. Without a remembered consent, the browser goes to `/oauth/consent`, and the user chooses Allow or
   Deny.
6. On Allow, the browser is sent to the app's redirect address with a code. The host exchanges the code
   and its PKCE verifier at `/connect/token` for an access token, plus a refresh token with
   `offline_access`.
7. The host calls the MCP server with the access token, refreshes it when it expires, and may revoke its
   refresh token at `/connect/revoke`.
8. The user can see and disconnect the app on the [[connected-apps]] page.

## Implementation

For developers. Layers and the architecture rules that place this code: [[application-layers]].

- **Wiring:** `OAuth/Setup/OAuthServerSetup.cs` `AddFiszkiOAuthServer` registers OpenIddict: the core
  with EF Core stores on `FiszkiDbContext`; the server with the endpoint paths from `OAuth/OAuthPaths.cs`
  `OAuthPaths`, both discovery addresses, the code and refresh flows with PKCE required, the three
  scopes, `RegisterResources` from the configured resources plus `IgnoreResourcePermissions` (clients carry
  no per-client resource permissions), `DisableAccessTokenEncryption`, the two token lifetimes, a zero
  refresh-token reuse leeway, the three custom handlers below, the keys (`AddKeys`) and passthrough of the
  authorization and token endpoints to the app. It also registers the rate limit policy
  `AuthorizationRateLimitPolicy` (fixed window partitioned by `HttpContext.Connection.RemoteIpAddress`,
  `unknown` when there is none), the metadata resolver, `IConnectedAppsService`, the
  `PreRegisteredClientsSeeder` background service (before the start in test mode) and the OAuth sign-in cookie. A `PostConfigure` leaves only
  `S256`, only the client authentication method `none`, and removes the `openid` scope that OpenIddict
  adds by default.
- **Endpoints:** `OAuth/Setup/OAuthServerSetup.cs` `MapFiszkiOAuthEndpoints` maps the authorization
  endpoint (GET and POST, rate limited, antiforgery checked by the endpoint itself for the consent form)
  and the token endpoint. Revocation, discovery and the key set are answered by OpenIddict alone.
- **Pipeline order:** `Program.cs` calls `AddFiszkiOAuthServer` after `AddFiszkiServices`, then runs
  HTTPS redirection, `UseOAuthPagesTransportSecurity`, `UseOAuthAvailability`, static files,
  antiforgery, `UseRateLimiter` (before authentication, because OpenIddict handles the authorization
  request inside `UseAuthentication` and a refused request must not fetch a document), authentication,
  authorization, the Razor components, and `MapFiszkiOAuthEndpoints`.
- **Options:** `OAuth/OAuthOptions.cs` `OAuthOptions` (configuration section `OAuth`: issuer, resources,
  the two keys, pre-registered clients; the issuer is inferred from the request when empty) and
  `OAuthScopes`.
- **Keys:** `OAuth/OAuthKeys.cs` `Load` reads an RSA private key in PEM, or that PEM in base64, of at
  least `OAuthKeys.MinimumRsaKeySize` bits, signs a test value to prove it works on the host, and derives
  a stable key id from the public key so the published key set does not change across restarts; and a
  symmetric key of `EncryptionKeyBytes` that encrypts codes and refresh tokens. Its failures are
  `InvalidOperationException`s that name the setting and contain no key material. Development and test mode use
  ephemeral keys instead, so their tokens die on restart. When loading fails, `AddKeys` gives OpenIddict
  throwaway keys so it can start and records an `OAuthKeyStatus`; `OAuth/Setup/OAuthServerSetup.cs`
  `UseOAuthAvailability` then answers 503 on every address `IsOAuthAddress` matches.
- **Client resolution:** `OAuth/Handlers/ResolveMetadataDocumentClient.cs` `ResolveMetadataDocumentClient`
  runs in OpenIddict's `ProcessAuthenticationContext` (authorization, token and revocation requests),
  just before OpenIddict validates the client id. For a metadata-document client id it calls the resolver
  and creates or updates the OpenIddict application with `OAuth/OAuthClientDescriptors.cs` `UpsertAsync`;
  every client gets the same shape from `Create` (public, explicit consent, PKCE required, code and refresh
  grants, the three endpoints and the three scopes). A failed resolution rejects the request with
  `invalid_client`. Other client ids are left to OpenIddict, which knows only applications in its table.
- **Resolver:** `OAuth/ClientMetadata/ClientMetadataDocumentResolver.cs` `ResolveAsync` (cache, fetch,
  `Validate`, `CacheDuration`), `IsMetadataDocumentClientId` (the client id form), and the HTTP handler
  from `CreateHandler`, whose `ConnectToPublicAddressAsync` resolves the host and refuses non-public
  addresses; the limits are `ClientMetadataFetchOptions`. Registered with a named `HttpClient`
  (`ClientMetadataDocuments`, user agent `Fiszki-OAuth/1.0`, plus a longer backstop timeout) by
  `OAuth/ClientMetadata/ClientMetadataServiceCollectionExtensions.cs` `AddClientMetadataDocuments`. The
  address ranges are in `OAuth/ClientMetadata/NetworkAddressPolicy.cs` `IsPublic`, the redirect rules in
  `OAuth/ClientMetadata/RedirectUriRules.cs` `IsAllowed` and `Matches`.
- **Redirect check:** `OAuth/Handlers/ValidateClientRedirectUriAllowingLoopbackPorts.cs`
  `ValidateClientRedirectUriAllowingLoopbackPorts` replaces OpenIddict's own redirect address handler on
  the authorization endpoint, at the same position. The token endpoint's check (the same address as in
  the code) is OpenIddict's, unchanged.
- **Discovery:** `OAuth/Handlers/AttachClientIdMetadataDocumentSupport.cs`
  `AttachClientIdMetadataDocumentSupport` adds `client_id_metadata_document_supported: true`, which
  OpenIddict does not know.
- **Authorization endpoint:** `OAuth/Endpoints/AuthorizationEndpoint.cs` `HandleAsync` authenticates only
  the OAuth sign-in scheme and challenges to the sign-in page; handles the consent POST (antiforgery,
  Allow creates a permanent authorization, Deny answers `access_denied`); reuses a valid permanent
  authorization that covers every requested scope; otherwise redirects to `/oauth/consent`.
  `CreatePrincipal` gives the token only the subject, scopes and resources as user data (OpenIddict adds
  its standard token claims), all destined for the access token; `Resources` falls back to the first configured resource;
  `CurrentAuthorizationRequestUrl` rebuilds the request as a GET address for the return trip.
- **Token endpoint:** `OAuth/Endpoints/TokenEndpoint.cs` `HandleAsync` reloads the user through
  `IUserService.GetByIdAsync` on every code exchange and refresh and answers `invalid_grant` for an
  inactive or missing account; otherwise it re-issues the stored claims.
- **OAuth sign-in cookie:** `OAuth/OAuthSignIn.cs` `AddOAuthSignInCookie`: scheme `FiszkiOAuth`, cookie
  `Fiszki.OAuthSignIn`, login path `/oauth/signin`, HTTP-only, SameSite Lax, Secure except in
  Development and test mode, fixed `Lifetime`. It is not the default scheme, so the website's own cookie
  setup and page protection are unchanged (see [[authentication-session]]).
- **Pages:** `Components/Pages/OAuth/SignIn.razor` (`SignInAsync`, `WrongCredentialsMessage`) and
  `Components/Pages/OAuth/Consent.razor` are marked `[ExcludeFromInteractiveRouting]`: they render on the
  server without interactivity, post plain HTML forms with antiforgery tokens and can set the cookie
  through `HttpContext`. They use Bootstrap markup, because MudBlazor components need interactivity.
  `Components/App.razor` `PageRenderMode` renders every other page interactive.
  `Components/Layout/OAuthLayout.razor` is a card layout without the app menu, so no link leads away from
  an authorization in progress. Return addresses are checked by `OAuth/OAuthReturnUrl.cs` `IsSafe`; scope
  texts come from `OAuth/OAuthScopeDescriptions.cs` `Describe`.
- **Pre-registered clients:** `OAuth/PreRegisteredClientsSeeder.cs` `PreRegisteredClientsSeeder` creates or updates
  the configured clients. Outside test mode it is a background service that waits until the website listens
  (`ExecuteAsync`), so the start never waits for the database. In test mode it runs before the start (`StartAsync`),
  because the integration tests use the test client on their first request. When the database cannot be reached or
  has no OpenIddict tables, it logs `PreRegisteredClientFailed`, which names the schema script, and the website
  keeps running. The client is then stored at the next start. Since 2026-12-23; before, it always ran before the
  start (archived change `move-database-to-azure-sql`, design D5; see [[database]]).
- **Data:** `Fiszki.Database/FiszkiDbContext.cs` `OnModelCreating` calls `UseOpenIddict` and widens the
  applications' client id column to `ClientIdMaxLength`. The single migration
  `Fiszki.Database/Migrations/20261223132210_InitialCreate.cs` `InitialCreate` creates the four tables
  (`OpenIddictApplications`, `OpenIddictAuthorizations`, `OpenIddictScopes`, `OpenIddictTokens`) with the rest of the
  schema. Their filtered unique indexes need `QUOTED_IDENTIFIER` on when
  `docs/migrations/20261223132210_InitialCreate.sql` is applied by hand, because the pipeline runs no migrations (see
  [[database]] and [[ci-cd-and-startup]]). The tables first came with change `add-oauth-authorization-server` as a
  PostgreSQL migration of their own. Packages: OpenIddict 7.9.0 in `Fiszki.csproj`
  and `Fiszki.Database/Fiszki.Database.csproj`.

### Test coverage

- **Database tests** run the OpenIddict store on SQL Server with the retries the applications use: a pre-registered
  client created and then updated through `OAuth/OAuthClientDescriptors.cs` `UpsertAsync`, a connected app listed
  and disconnected with its tokens revoked, a token redeemed, and the store's retrying strategy itself
  (`Fiszki.DatabaseTests/OpenIddictStoreTests.cs` `PreRegisteredClient_IsCreatedAndThenUpdated`,
  `ConnectedApp_IsListedWithItsDate_AndDisconnectingRevokesItsTokens`, `RedeemingAToken_MarksItRedeemedOnce`,
  `TheStore_UsesTheRetryingStrategy`). No operation needed wrapping in an execution strategy.
- **Integration tests** in `Fiszki.Tests/Integration/OAuth/` run the real website in test mode, with
  metadata documents served from memory instead of the network and a random client address per request
  (`Fiszki.Tests/Integration/OAuth/OAuthWebApplicationFactory.cs` `OAuthWebApplicationFactory`,
  `TestRemoteAddressFilter`). They walk the flow like a browser and a host
  (`Fiszki.Tests/Integration/OAuth/OAuthFlow.cs` `OAuthFlow`): discovery, metadata clients, redirect
  addresses, the authorization flow and consent, the sign-in page, the token endpoint and the rate
  limit. `TransportSecurityTests` and `OAuthAvailabilityTests` run a production-like website (Production
  environment, keys from settings, in-memory database).
- **Unit tests** in `Fiszki.Tests/OAuth/`: address and redirect rules, the metadata resolver (fetching,
  limits, caching, client id form) and key loading.
- **Browser tests:** `Fiszki.FunctionalTests/Features/OAuthAuthorization.feature` drives the
  pre-registered test client (`Fiszki.FunctionalTests/PageObjects/OAuthAuthorizationPage.cs`
  `OAuthAuthorizationPage`), observing the request to its loopback callback.
- **Not tested:** `prompt=none`; clearing the cookie of a deactivated account; the blocking message on
  the OAuth sign-in page (only the Login page has a scenario, see [[login-throttling]]); any claim other
  than `sub`, `scope`, `aud`, `exp` and `iat` (the design also names `client_id`); real MCP hosts.

### Behavior worth knowing (code reading)

- **Removing a pre-registered client does not remove it.** The seeder only creates and updates; a client
  taken out of the configuration keeps its application row and stays accepted until the row is deleted
  from the database (`OAuth/PreRegisteredClientsSeeder.cs` `PreRegisteredClientsSeeder`).
- **The consent page trusts nothing it displays.** It reads the client and redirect address from the
  return address for display only; the decision counts only after OpenIddict validates the whole request
  again on the POST to `/connect/authorize` (`Components/Pages/OAuth/Consent.razor`).
- **Durations written into texts.** The `offline_access` description states a duration as literal text,
  while the real lifetime is `OAuthServerSetup.RefreshTokenLifetime`; they agree at this commit, but
  changing the constant would not change the text (`OAuth/OAuthScopeDescriptions.cs` `Describe`).
- **No pruning.** Authorizations and tokens are never deleted, and every refresh adds a token row; the
  archived design accepts this for now
  (`openspec/changes/archive/2026-12-13-add-oauth-authorization-server/design.md`).

## Dependencies and side effects

- **Outbound requests.** The website fetches client metadata documents over HTTPS from the addresses
  apps use as client ids (for example the hosts of AI assistants).
- **Database rows.** Every new metadata-document client that passes validation creates a row in
  `OpenIddictApplications`; consents and tokens are stored too.
- **Shared sign-in.** Uses `IUserService.LoginAsync` (`Fiszki.Services/Services/UserService.cs`
  `LoginAsync`) like the Login page: same credential rules, same [[login-throttling]] limit.
- **MCP server.** Validates the access tokens with the published key set, checks that the user is active
  and checks one scope per tool ([[mcp-server]]).
- **Connected apps.** Lists and revokes the stored consents ([[connected-apps]]).
- **Menu and other pages.** `/connected-apps` does not count as an OAuth address (paths are matched by
  segment), so it keeps working while OAuth answers 503 (`Fiszki.Tests/Integration/OAuth/OAuthAvailabilityTests.cs`
  `TheWebsiteStillServesItsPages`).
- **Logs.** Every error response of the authorization, token and revocation endpoints is logged as `OAuthErrorReturned` with the endpoint, the client id and the error code, including the errors OpenIddict produces itself (`access_denied`, `login_required` and `consent_required` at Information, others at Warning); consent granted and denied, codes and tokens issued, refused redirect addresses, client metadata documents fetched or refused, and requests refused by the rate limit (path only, never the caller's address) have events of their own. Never `state`, the code challenge, the redirect address, a code or a token (`OAuth/Handlers/LogOAuthErrorResponses.cs` `LogOAuthErrorResponses`). OpenIddict's own Information logs, which hold request parameters, are not written (library levels at Warning). See [[application-logging]].

## Discrepancies

- **Sign-in "each time" with a remembered consent (2026-12-13).** The spec says, under requirement
  "Remembered consent" (`openspec/specs/oauth-authorization/spec.md`), "Sign-in is still required each
  time." The code reuses the OAuth sign-in cookie: within `OAuthSignIn.Lifetime`, a new authorization in
  the same browser goes straight to the consent decision, and with a remembered consent straight back to
  the app, without a new sign-in (`OAuth/Endpoints/AuthorizationEndpoint.cs` `HandleAsync`;
  `Fiszki.Tests/Integration/OAuth/AuthorizationFlowTests.cs` `RememberedConsent_SameOrFewerScopes_SkipTheConsentPage`
  gets a code without signing in again, while `RememberedConsent_StillRequiresSignIn` uses a new browser).
  The spec's requirement "Authorization sign-in is separate from the web app login" allows this short
  memory, so the two requirements read differently. The code wins: sign-in is required again only in
  another browser or after the cookie has expired.

## Related

- [[database]]
- [[connected-apps]]
- [[login-throttling]]
- [[mcp-server]]
- [[credential-rules]]
- [[user-login-and-logout]]
- [[authentication-session]]
- [[application-layers]]
- [[ci-cd-and-startup]]
- [[user-entity]]
