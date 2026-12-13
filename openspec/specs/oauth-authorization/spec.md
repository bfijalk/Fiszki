# oauth-authorization Specification

## Purpose

Lets apps outside the Fiszki web app, such as MCP hosts, act for a Fiszki user after that user signs in
with their Fiszki email and password and agrees, using OAuth 2.1 as the MCP authorization specification
requires.

## Requirements

### Requirement: Authorization server metadata
The system SHALL publish OAuth authorization server metadata at the standard well-known addresses. The
metadata SHALL name the authorization, token and revocation endpoints and the supported scopes, SHALL
state `client_id_metadata_document_supported: true` and `none` as the only token endpoint
authentication method, S256 as the only PKCE method, and authorization code and refresh token as the
only grant types. It SHALL NOT name a registration endpoint.

#### Scenario: A host discovers the server
- **WHEN** a client requests the authorization server metadata
- **THEN** the response names the authorization, token and revocation endpoints and no registration endpoint
- **AND** lists the scopes `leaderboard:read`, `flashcards:read` and `offline_access`
- **AND** states `client_id_metadata_document_supported: true`, `none` as the only token endpoint authentication method, `S256` as the only code challenge method, and `authorization_code` and `refresh_token` as the only grant types

### Requirement: Clients identified by a metadata document
The system SHALL accept as a client id an HTTPS address with a path, fetch the JSON document at that
address, and accept the client only when the document's `client_id` equals the address exactly and it
has a `client_name` and at least one redirect address. It SHALL treat every such client as public: no
client authentication at the token endpoint.

#### Scenario: Valid metadata document
- **GIVEN** `https://app.example.com/oauth/client.json` returns a document with that exact `client_id`, a `client_name` and an HTTPS redirect address
- **WHEN** an authorization request uses that address as its client id
- **THEN** the system accepts the client and continues with the sign-in

#### Scenario: Mismatched client id
- **GIVEN** the document at the client id address has a different `client_id`
- **WHEN** an authorization request uses that address as its client id
- **THEN** Fiszki shows an error page, does not redirect the user and issues no code

#### Scenario: Missing name or redirect addresses
- **GIVEN** the document has no `client_name` or no redirect address
- **WHEN** an authorization request uses its address as the client id
- **THEN** Fiszki shows an error page, does not redirect the user and issues no code

### Requirement: Safe fetching of metadata documents
The system SHALL fetch a metadata document only over HTTPS and SHALL NOT connect to private, loopback or
link-local network addresses. It SHALL NOT follow redirects, SHALL give up after a time limit or a size limit, and
SHALL keep a fetched document no longer than a maximum cache time, less when its caching headers say so.
The limits are the `Timeout`, `MaxBytes` and `MaxCacheDuration` options of `ClientMetadataFetchOptions`.

#### Scenario: Address on a private network
- **WHEN** an authorization request uses a client id whose host resolves to `10.0.0.5`
- **THEN** the system does not connect to that host and shows an error page

#### Scenario: Redirect instead of a document
- **WHEN** the client id address answers with a redirect
- **THEN** the system does not follow it and shows an error page

#### Scenario: Document too large
- **WHEN** the client id address returns more than the size limit
- **THEN** the system stops reading and shows an error page

### Requirement: Pre-registered clients
Besides metadata-document clients, the system SHALL accept only clients registered by the operator in its
configuration. Any other client id SHALL be refused with an error page and no redirect.

#### Scenario: Unknown plain client id
- **WHEN** an authorization request uses the client id `some-app` that is not pre-registered
- **THEN** Fiszki shows an error page, does not redirect the user and issues no code

### Requirement: Redirect address rules
The system SHALL accept only redirect addresses that use HTTPS, or HTTP to the user's own machine
(`localhost`, `127.0.0.1` or `[::1]`). It SHALL send the user back only to an address the client
declared, compared exactly, except that the port of a loopback address SHALL be ignored.

#### Scenario: Plain HTTP to another host refused
- **GIVEN** a metadata document whose only redirect address is `http://example.com/callback`
- **WHEN** an authorization request uses that document's client id
- **THEN** Fiszki shows an error page and does not redirect the user

#### Scenario: Loopback on another port
- **GIVEN** a client that declared `http://127.0.0.1/callback`
- **WHEN** an authorization request uses the redirect address `http://127.0.0.1:53682/callback`
- **THEN** the address is accepted

#### Scenario: Undeclared redirect address
- **WHEN** an authorization request names a redirect address the client did not declare
- **THEN** Fiszki shows an error page and does not redirect the user anywhere

### Requirement: Authorization code with PKCE
The system SHALL issue authorization codes only to requests that carry a PKCE code challenge with the
S256 method. The token endpoint SHALL exchange a code only together with the matching code verifier,
and only once.

#### Scenario: No code challenge
- **WHEN** an authorization request has no code challenge
- **THEN** the request is refused and no code is issued

#### Scenario: Plain method refused
- **WHEN** an authorization request uses the code challenge method `plain`
- **THEN** the request is refused and no code is issued

#### Scenario: Wrong verifier
- **WHEN** a client exchanges a valid code with a code verifier that does not match the challenge
- **THEN** the token endpoint answers `invalid_grant` and issues no token

#### Scenario: Code used twice
- **GIVEN** a code that was already exchanged for tokens
- **WHEN** a client exchanges it again
- **THEN** the token endpoint answers `invalid_grant`

### Requirement: Sign-in during authorization
When an authorization request arrives, the system SHALL ask the user for their Fiszki email and
password on a Fiszki page. It SHALL accept the same accounts and apply the same credential checks as
the Login page. Wrong email and wrong password SHALL produce the same message, and an inactive account
SHALL be refused.

#### Scenario: Correct credentials
- **WHEN** the user signs in with the email and password of an active account
- **THEN** the consent page is shown, or the app is sent back with a code if consent was given before

#### Scenario: Wrong password
- **WHEN** the user enters a known email with a wrong password
- **THEN** the sign-in page shows the same message as for an unknown email and no code is issued

#### Scenario: Inactive account
- **WHEN** the user signs in with the correct credentials of an inactive account
- **THEN** the sign-in is refused and no code is issued

### Requirement: Authorization sign-in is separate from the web app login
Signing in on the authorization sign-in page SHALL NOT log the user into the Fiszki web app. Being
logged into the web app SHALL NOT skip the authorization sign-in. The authorization sign-in SHALL be
remembered by the browser only for a short time, `OAuthSignIn.Lifetime`.

#### Scenario: Web app login does not skip the sign-in
- **GIVEN** the user is logged into the Fiszki web app in the same browser
- **WHEN** an app starts an authorization
- **THEN** the sign-in page is shown

#### Scenario: Authorization sign-in does not log into the web app
- **GIVEN** the user signed in on the authorization sign-in page
- **WHEN** the user opens the Fiszki web app in the same browser
- **THEN** the web app shows the user as not logged in

### Requirement: Consent page
After sign-in, the system SHALL show a consent page with the app's name marked as not verified by Fiszki,
the domain that published the app's metadata document, the host the user will be sent back to, each
requested scope in plain words, and that the data will be sent to that app. The user SHALL choose Allow
or Deny.

#### Scenario: Allow
- **WHEN** the user chooses Allow
- **THEN** the system stores the consent, issues a code and sends the user back to the app's redirect address

#### Scenario: Deny
- **WHEN** the user chooses Deny
- **THEN** the system sends the user back with the error `access_denied`, issues no code and stores no consent

#### Scenario: What the page names
- **GIVEN** a client whose metadata document is at `https://app.example.com/oauth/client.json`, named "Example Assistant", redirecting to `https://callback.example.net/oauth`
- **WHEN** the consent page is shown
- **THEN** it names "Example Assistant" as not verified, `app.example.com` as the publisher of the metadata document, and `callback.example.net` as the return host

### Requirement: Warning for loopback-only clients
When every redirect address of the client is a loopback address, the consent page SHALL also warn that
the app runs on the user's computer and that the user should allow it only if they started the
connection themselves.

#### Scenario: Desktop tool
- **GIVEN** a client whose only redirect addresses are `http://localhost/callback` and `http://127.0.0.1/callback`
- **WHEN** the consent page is shown
- **THEN** it shows the warning about an app running on the user's computer

### Requirement: Remembered consent
Once the user has allowed an app, the system SHALL skip the consent page for later authorizations by
the same app that ask for the same scopes or fewer. It SHALL ask again when the app asks for a scope the
user has not allowed, or after the user disconnected the app. Sign-in is still required each time.

#### Scenario: Same scopes again
- **GIVEN** the user allowed an app `leaderboard:read` and `flashcards:read`
- **WHEN** the same app starts a new authorization for `leaderboard:read`
- **THEN** after sign-in the app gets a code without the consent page

#### Scenario: After disconnecting
- **GIVEN** the user disconnected an app on the Connected apps page
- **WHEN** the same app starts a new authorization
- **THEN** the consent page is shown again

### Requirement: Supported scopes
The system SHALL support only the scopes `leaderboard:read` (read the leaderboard), `flashcards:read`
(read flashcards) and `offline_access` (stay connected with a refresh token). No scope SHALL allow
creating, changing or deleting data. A request for any other scope SHALL be refused with `invalid_scope`.

#### Scenario: Unknown scope
- **WHEN** an authorization request asks for the scope `flashcards:write`
- **THEN** the request is refused with the error `invalid_scope`

### Requirement: Access token audience
The system SHALL issue access tokens only for a resource in its configured list, which holds the MCP
server's address. A request naming any other resource SHALL be refused with `invalid_target`. A request
naming no resource SHALL get a token for the MCP server.

#### Scenario: Token for the MCP server
- **WHEN** a client requests a token for the MCP server's address
- **THEN** the access token's audience is exactly that address

#### Scenario: Unknown resource
- **WHEN** a client requests a token for `https://other.example.com/mcp`
- **THEN** the request is refused with the error `invalid_target`

### Requirement: Access token content and lifetime
An access token SHALL identify the user only by their Fiszki user id and SHALL carry the granted scopes.
It SHALL NOT contain the user's email or any password data. It SHALL expire after the short lifetime
`OAuthServerSetup.AccessTokenLifetime`.

#### Scenario: Token content
- **WHEN** the user allows an app and the app exchanges the code
- **THEN** the access token's subject is the user's Fiszki id, it lists the granted scopes, contains no email and expires one `AccessTokenLifetime` after issue

### Requirement: Refresh tokens
When the user granted `offline_access`, the system SHALL issue a refresh token valid for
`OAuthServerSetup.RefreshTokenLifetime`. Each
use SHALL return a new refresh token and invalidate the used one. A refresh SHALL be refused when the
authorization was revoked or the account is inactive.

#### Scenario: Rotation
- **GIVEN** a client used a refresh token and received a new one
- **WHEN** the client presents the old refresh token again
- **THEN** the token endpoint answers `invalid_grant`

#### Scenario: Revoked authorization
- **GIVEN** the user disconnected the app on the Connected apps page
- **WHEN** the app presents its refresh token
- **THEN** the token endpoint answers `invalid_grant`

#### Scenario: Inactive account
- **GIVEN** the user's account became inactive after the app connected
- **WHEN** the app presents its refresh token
- **THEN** the token endpoint answers `invalid_grant`

### Requirement: Token revocation by the client
The system SHALL let a client revoke its own refresh token through the revocation endpoint. A revoked
refresh token SHALL NOT be accepted again.

#### Scenario: Client revokes its token
- **WHEN** a client revokes its refresh token and later presents it at the token endpoint
- **THEN** the token endpoint answers `invalid_grant`

### Requirement: Authorization request rate limit
The system SHALL accept at most a set number of authorization requests per minute from one network
address, `OAuthServerSetup.AuthorizationRequestsPerMinute`, and SHALL refuse further requests from that
address until the minute has passed.

#### Scenario: Burst of requests
- **GIVEN** as many authorization requests as the limit came from one network address within the last minute
- **WHEN** another authorization request arrives from that address
- **THEN** it is refused and no metadata document is fetched

### Requirement: OAuth problems do not take the website down
Outside local development, when the OAuth keys are missing or cannot be used, the system SHALL still
start and serve the website. It SHALL answer every OAuth address (authorization, token and revocation
endpoints, server metadata, key set, sign-in and consent pages) with HTTP 503 and SHALL log the reason
without any key material.

#### Scenario: Keys not configured
- **GIVEN** the production configuration has no OAuth keys
- **WHEN** a visitor opens the home page and a client requests the server metadata
- **THEN** the home page is served and the metadata request is answered with 503

#### Scenario: Keys unusable
- **GIVEN** the production configuration holds an OAuth signing key that is not a usable RSA private key
- **WHEN** the application starts
- **THEN** the website works, OAuth addresses answer 503, and the log names the setting without showing its value

### Requirement: HTTPS only
Outside local development, the system SHALL serve the authorization endpoints, the sign-in page and the
consent page only over HTTPS.

#### Scenario: Plain HTTP request
- **WHEN** a request reaches an authorization endpoint over plain HTTP outside local development
- **THEN** it is redirected to HTTPS or refused, and no code or token is issued over HTTP
