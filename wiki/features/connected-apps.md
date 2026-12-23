---
title: Connected apps
type: feature
summary: The /connected-apps page where a logged-in user sees the outside apps (such as AI assistants) they allowed to read their Fiszki data, with name, publisher, access in plain words and date, and disconnects one, which revokes its consent and refresh tokens while an access token it already holds runs out on its own; a password change can disconnect them all at once.
tags: [connected-apps, apps, authorized-apps, third-party-apps, oauth, consent, disconnect, disconnect-all, revoke, revocation, remove-access, ai-assistant, mcp-host, privacy, menu, refresh-token, access-token, password-change, logging]
sources:
  - openspec/specs/connected-apps/spec.md
  - openspec/specs/site-navigation/spec.md
  - Fiszki.FunctionalTests/Features/ConnectedApps.feature
  - Fiszki.FunctionalTests/Features/Navigation.feature
  - Fiszki.FunctionalTests/Steps/ConnectedAppsSteps.cs
  - Fiszki.FunctionalTests/PageObjects/OAuthAuthorizationPage.cs
  - Components/Pages/ConnectedApps.razor
  - Components/Layout/NavMenu.razor
  - OAuth/ConnectedApps/ConnectedAppsService.cs
  - OAuth/OAuthScopeDescriptions.cs
  - OAuth/Setup/OAuthServerSetup.cs
  - OAuth/Endpoints/AuthorizationEndpoint.cs
  - OAuth/ClientMetadata/ClientMetadataDocumentResolver.cs
  - Program.cs
  - Fiszki.Tests/Integration/OAuth/ConnectedAppsServiceTests.cs
  - Fiszki.Tests/Integration/OAuth/TokenEndpointTests.cs
  - Fiszki.Tests/Integration/OAuth/AuthorizationFlowTests.cs
  - Fiszki.Tests/Integration/OAuth/OAuthAvailabilityTests.cs
  - openspec/specs/account-settings/spec.md
  - Components/Pages/Account.razor
verified_commit: 093e88ab30eeef6948c48d9d461eac98b16e2019
confidence: medium
---

# Connected apps

## Summary

The Connected apps page (`/connected-apps`, menu item "Connected apps" after Leaderboard) lists the
outside apps, such as MCP hosts (AI assistants), that the logged-in user allowed through
[[oauth-authorization]], and lets the user disconnect each one. Disconnecting revokes the app's consent
and tokens, so the app cannot get new access without a new sign-in and consent; an access token it
already holds keeps working at the [[mcp-server]] until it expires.

## Business rules

For analysts. Each rule cites the requirement in `openspec/specs/connected-apps/spec.md`, a scenario or
a test.

1. **Logged-in users only.** The page is protected like the other logged-in pages, and the menu shows
   "Connected apps" only to logged-in users, after Leaderboard and above the separator. A visitor who
   opens the address directly is redirected to `/login` by the website's default cookie scheme. Because
   the website login lives in the browser connection, a full page load always arrives logged out, so a
   user reaches the page through the menu. (`openspec/specs/connected-apps/spec.md`, requirement
   "Connected apps page access"; `Components/Pages/ConnectedApps.razor` `Authorize`; the redirect:
   `Fiszki.Tests/Integration/OAuth/OAuthAvailabilityTests.cs` `TheWebsiteStillServesItsPages`; the menu:
   `Fiszki.FunctionalTests/Features/Navigation.feature`, scenario "Menu order for a logged-in user", and
   `openspec/specs/site-navigation/spec.md`, requirement "Logged-in items above public items"; see
   [[site-navigation]])
2. **What a row shows.** For each app the user allowed and has not disconnected: the name the app
   declared in its metadata document, the host that publishes that document ("Registered in this Fiszki
   installation" for a pre-registered client), the access in plain words (one line per scope, in the
   order leaderboard, flashcards, staying connected, with the texts of the consent page) and "Allowed"
   followed by the date and time. The newest consent comes first. (`openspec/specs/connected-apps/spec.md`,
   requirement "List of connected apps"; `Fiszki.Tests/Integration/OAuth/ConnectedAppsServiceTests.cs`
   `List_ShowsTheAppWithNamePublisherScopesAndDate`; `Fiszki.FunctionalTests/Features/ConnectedApps.feature`,
   scenario "An app I allowed is listed")
3. **Only the user's own apps.** Apps another user allowed are never listed.
   (`openspec/specs/connected-apps/spec.md`, requirement "List of connected apps";
   `Fiszki.Tests/Integration/OAuth/ConnectedAppsServiceTests.cs` `List_ShowsOnlyTheUsersOwnApps`)
4. **Nothing connected.** With no connected app the page shows "No apps are connected to your account."
   (`Fiszki.FunctionalTests/Features/ConnectedApps.feature`, scenario "No app is connected yet";
   `Fiszki.Tests/Integration/OAuth/ConnectedAppsServiceTests.cs` `List_IsEmptyForAUserWhoNeverAllowedAnApp`)
5. **One row per app.** When the user allowed the same app more than once (for example first
   `leaderboard:read`, later also `flashcards:read`, which creates a second consent), the row shows the
   union of the scopes and the date of the latest consent. Backed by: code only
   (`OAuth/ConnectedApps/ConnectedAppsService.cs` `ListAsync`).
6. **Disconnect asks first.** Each row has a Disconnect button. A dialog titled "Disconnect" with the
   app's name says that the app "will no longer be able to read your Fiszki data. To use it again, you
   will have to sign in and allow it again." and offers Cancel and Disconnect. Cancel, or the close button, changes nothing: the
   app stays listed and its refresh token still works. (`openspec/specs/connected-apps/spec.md`,
   requirement "Disconnect an app"; `Fiszki.FunctionalTests/Features/ConnectedApps.feature`, scenario
   "Cancelling a disconnect keeps the app connected")
7. **Confirming revokes the access.** Confirming revokes every valid consent the user gave that app and
   every token issued under them, then reloads the list in place, without a page reload. The app
   disappears, and its refresh token is answered with `invalid_grant`.
   (`openspec/specs/connected-apps/spec.md`, requirement "Disconnect an app";
   `Fiszki.FunctionalTests/Features/ConnectedApps.feature`, scenario "Disconnecting an app removes it and refuses its refresh token";
   `Fiszki.Tests/Integration/OAuth/ConnectedAppsServiceTests.cs` `Disconnect_RevokesTheAuthorizationAndItsTokens`)
8. **Another user's app cannot be touched.** Disconnect works on the consents of the logged-in user
   only; with an app this user never allowed it does nothing.
   (`Fiszki.Tests/Integration/OAuth/ConnectedAppsServiceTests.cs` `Disconnect_WithAnotherUsersId_ChangesNothing`)
9. **Access ends after a disconnect, an access token only when it expires.** The app cannot get a new
   access token without a new sign-in and consent: its refresh token is refused, and its next
   authorization shows the consent page again. An access token issued before the disconnect keeps
   working at the MCP server until it expires, at most `OAuthServerSetup.AccessTokenLifetime` later,
   because access tokens are self-contained and the MCP server does not look up revocations. The page's
   introduction says so: "Disconnecting an app stops it from getting new access; access it already has
   ends within" a number of minutes. (`openspec/specs/connected-apps/spec.md`, requirement
   "Access ends after disconnect"; `Fiszki.Tests/Integration/OAuth/TokenEndpointTests.cs`
   `RevokedAuthorization_RefreshIsInvalidGrant`; `openspec/specs/oauth-authorization/spec.md`,
   requirement "Remembered consent")
10. **Error messages.** "Unable to determine current user." when the login has no user id; "The
    connected apps could not be loaded. Please try again later." when listing fails; "The app could not
    be disconnected. Please try again later." when disconnecting fails. The technical error goes to the
    server console. Backed by: code only (`Components/Pages/ConnectedApps.razor` `LoadAsync`,
    `ConfirmDisconnect`).
11. **A password change can disconnect every app at once.** On the Account page the checkbox "Also
    disconnect all connected apps" (checked by default) disconnects all of the user's apps after a
    successful password change, exactly as Disconnect does for one, and none of another user's; see
    [[account-settings]]. Backed by: integration test
    (`Fiszki.Tests/Integration/OAuth/ConnectedAppsServiceTests.cs` `DisconnectAll_RevokesEveryAppOfTheUser_AndNoneOfAnotherUser`);
    OpenSpec (`openspec/specs/account-settings/spec.md`, requirement "Disconnecting connected apps on password change").

## User flow

1. The logged-in user clicks **Connected apps** in the menu.
2. The page shows a spinner, then the list or the empty message.
3. The user clicks **Disconnect** on a row; the confirmation dialog opens.
4. **Cancel** closes it. **Disconnect** (disabled while it runs) revokes the access, and the list
   reloads without the app.

## Implementation

For developers. How the consents are created: [[oauth-authorization]].

- **UI:** `Components/Pages/ConnectedApps.razor`, an ordinary interactive page with the `Authorize`
  attribute, Bootstrap markup and its own modal (not a MudBlazor dialog). `OnInitializedAsync` reads the
  user id from the `NameIdentifier` claim through `AuthenticationStateProvider`, as the Flashcards page
  does (see [[authentication-session]]); `LoadAsync` lists; `AskToDisconnect`, `CancelDisconnect` and
  `ConfirmDisconnect` drive the dialog.
- **Service:** `OAuth/ConnectedApps/ConnectedAppsService.cs` `IConnectedAppsService` with `ListAsync`,
  `DisconnectAsync` and `DisconnectAllAsync` (every app of the user, returns how many; used by the Account
  page after a password change), all taking the user id. `ConnectedAppsService` uses OpenIddict's application,
  authorization and token managers, so the page never touches OpenIddict and the ownership check sits in
  one place. `ValidConsentsAsync` yields the user's authorizations (subject = user id) that are valid and
  permanent. `DisconnectAsync` revokes each of them for the given app with `TryRevokeAsync`, then each
  token tied to it one by one (the bulk revoke needs a database feature the in-memory test database
  lacks). The publisher is the host of the client id when the client id is a metadata document address
  (`OAuth/ClientMetadata/ClientMetadataDocumentResolver.cs` `IsMetadataDocumentClientId`).
- **Where it lives:** in the website (namespace `Fiszki.OAuth.ConnectedApps`), not in `Fiszki.Services`,
  because it depends on OpenIddict; registered as scoped in `OAuth/Setup/OAuthServerSetup.cs`
  `AddFiszkiOAuthServer`.
- **Scope texts:** `OAuth/OAuthScopeDescriptions.cs` `Describe`, shared with the consent page.
- **Menu:** `Components/Layout/NavMenu.razor`, link `nav-connected-apps` inside the logged-in group,
  followed by Account (see [[site-navigation]]).
- **Data:** the OpenIddict tables `OpenIddictAuthorizations`, `OpenIddictTokens` and
  `OpenIddictApplications`; see [[oauth-authorization]].
- **Test selectors:** `connected-apps-page`, `connected-apps-loading`, `connected-apps-empty`,
  `connected-apps-error`, `connected-apps-list`, `connected-app-row` (with `data-application-id`),
  `connected-app-name`, `connected-app-publisher`, `connected-app-scopes`, `connected-app-date`,
  `connected-app-disconnect`, `disconnect-confirmation-modal`, `cancel-disconnect-button`,
  `confirm-disconnect-button`.

### Test coverage

- **Integration tests:** `Fiszki.Tests/Integration/OAuth/ConnectedAppsServiceTests.cs` runs the service
  on the real OpenIddict managers in the test-mode website, after a real authorization flow.
- **Browser tests:** `Fiszki.FunctionalTests/Features/ConnectedApps.feature`; each scenario uses a fresh
  account, and "the test client is connected to my account" runs the real flow with the pre-registered
  test client (`Fiszki.FunctionalTests/Steps/ConnectedAppsSteps.cs` `GivenTheTestClientIsConnectedToMyAccount`),
  whose refresh token the last steps try.
- **Not tested:** the error messages, the date format, one row for several consents, and that an access
  token issued before a disconnect keeps working until it expires.

### Behavior worth knowing (code reading)

- **Server time zone.** The date is converted with `ToLocalTime()` inside the Blazor Server circuit, so
  it is shown in the server's time zone, not the user's (`Components/Pages/ConnectedApps.razor`).
- **The minutes in the introduction are literal text,** not read from
  `OAuthServerSetup.AccessTokenLifetime`; they agree at this commit, but changing the constant would not
  change the text.
- **Not switched off with OAuth.** `/connected-apps` is not an OAuth address, so when OAuth answers 503
  the page is still served (`Fiszki.Tests/Integration/OAuth/OAuthAvailabilityTests.cs`
  `TheWebsiteStillServesItsPages`); listing and disconnecting only use the database.
- **Deleted clients disappear.** Consents whose application row no longer exists are skipped
  (`OAuth/ConnectedApps/ConnectedAppsService.cs` `ListAsync`).

## Dependencies and side effects

- Lists what [[oauth-authorization]] stores on Allow, and revokes it; a revoked consent makes the
  consent page appear again on the app's next authorization.
- The [[mcp-server]] keeps accepting an already issued access token until it expires.
- Menu order and separators: [[site-navigation]].
- **Logs.** Disconnecting an app is logged as `AppDisconnected` with the account id, the client id and the number of revoked tokens; disconnecting all of them as `AllAppsDisconnected`; a revocation that did not fully succeed as `AppRevocationIncomplete` (`OAuth/ConnectedApps/ConnectedAppsService.cs` `DisconnectAsync`). See [[application-logging]].

## Related

- [[oauth-authorization]]
- [[mcp-server]]
- [[site-navigation]]
- [[authentication-session]]
- [[login-throttling]]
- [[account-settings]]
