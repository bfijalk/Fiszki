---
title: Authentication state and sessions
type: architecture
summary: How the website remembers who is logged in (an in-memory object per browser connection, changed through IUserSession), how protected pages send visitors to /login, the separate OAuth sign-in cookie that never logs into the website, where roles are (not) used, and why a reload logs the user out.
tags: [authentication, session, state, claims, circuit, blazor, cookie, authorize, roles, custom-auth-state-provider, protected-pages, redirect, login-redirect, logout, user-session, iusersession, oauth-sign-in-cookie, connected-apps]
sources:
  - Authentication/CustomAuthStateProvider.cs
  - Authentication/IUserSession.cs
  - Fiszki.Tests/Integration/UserSessionRegistrationTests.cs
  - Fiszki.Tests/Integration/OAuth/OAuthAvailabilityTests.cs
  - Fiszki.ArchitectureTests/LayerTests.cs
  - Program.cs
  - Components/App.razor
  - Components/Routes.razor
  - Components/Layout/NavMenu.razor
  - Components/Pages/Login.razor
  - Components/Pages/Register.razor
  - Components/Pages/Logout.razor
  - Components/Pages/Flashcards.razor
  - Components/Pages/GeneratePage.razor
  - Components/Pages/Leaderboard.razor
  - Components/Pages/ConnectedApps.razor
  - Components/Pages/OAuth/SignIn.razor
  - Components/Pages/OAuth/Consent.razor
  - OAuth/OAuthSignIn.cs
  - OAuth/Setup/OAuthServerSetup.cs
  - OAuth/Endpoints/AuthorizationEndpoint.cs
  - Fiszki.FunctionalTests/Features/Leaderboard.feature
  - Fiszki.FunctionalTests/Features/OAuthAuthorization.feature
  - Components/Pages/Account.razor
verified_commit: 4ff449cb51120d79e1fba0f028fe9959aa465f9d
confidence: high
---

# Authentication state and sessions

## Responsibility

Decide who the current user is, make that visible to pages and services, and guard the pages that
need a login. The website's own login uses no tokens and no authentication cookie: the "session" is an
object in the server's memory, one per browser connection. The user-facing flows are in
[[user-registration]] and [[user-login-and-logout]].

Since the OAuth authorization server was added, the website also issues tokens and sets a cookie, but
only for apps outside it (MCP hosts): a short-lived sign-in cookie on the OAuth sign-in page and tokens
for the app. Neither logs anyone into the website (see "The OAuth sign-in cookie" below and
[[oauth-authorization]]).

## Structure

```
 Login / Register page
        |  on success: IUserSession.MarkUserAsAuthenticated(user)
        v
 CustomAuthStateProvider (scoped = one per connection)
   seen as IUserSession by pages and as AuthenticationStateProvider by Blazor
   holds one ClaimsPrincipal in a field
        |  GetAuthenticationStateAsync
        v
 Routes (AuthorizeRouteView) + NavMenu (AuthorizeView) + pages reading the user id claim
        ^
        |  on logout: IUserSession.MarkUserAsLoggedOut()   (/logout page; the menu button opens it)

 Full page request for a protected page (no live connection yet)
        |  authorization middleware, default cookie scheme finds no cookie
        v
 redirect to /login
```

- **Provider:** `Authentication/CustomAuthStateProvider.cs` `CustomAuthStateProvider`, part of the
  website (namespace `Fiszki.Authentication`, not `Fiszki.Services`), keeps the current user in a
  field, starting as an empty (anonymous) identity. `MarkUserAsAuthenticated` builds an identity with
  three claims, user id (`NameIdentifier`), email (`Name`) and role (`Role`), and notifies the
  framework; `MarkUserAsLoggedOut` resets it.
- **The pages' view of it:** `Authentication/IUserSession.cs` `IUserSession` has only these two
  methods. Pages inject it and never cast the framework's provider to the class; an architecture test
  keeps it that way (`Fiszki.ArchitectureTests/LayerTests.cs`
  `Blazor_components_do_not_depend_on_a_concrete_authentication_state_provider`; see
  [[application-layers]]). Pages that only read the user inject the framework's
  `AuthenticationStateProvider`, for example the Connected apps page
  (`Components/Pages/ConnectedApps.razor` `OnInitializedAsync`).
- **Registration in the container:** `Program.cs` registers `CustomAuthStateProvider` as **scoped**
  and resolves both `AuthenticationStateProvider` and `IUserSession` to that same object, so a login
  through the session is what Blazor reads; it also adds the authorization services and the cascading
  authentication state. Tested on the real `Program`
  (`Fiszki.Tests/Integration/UserSessionRegistrationTests.cs`
  `UserSession_AndAuthenticationStateProvider_AreTheSameObjectWithinACircuit`,
  `EachCircuit_GetsItsOwnUserSession`).
- **Callers:** the Login and Register pages mark the user as logged in; the Logout page marks the user
  as logged out, and the menu's Logout button only navigates there, so a page with unsaved work (Generate) can
  ask before the login is cleared (since 2026-12-24, see [[ai-flashcard-generation]]).

## How it behaves

- **Lifetime.** A scoped service in an interactive Blazor Server application lives as long as the
  user's connection (circuit). A page reload or a new browser tab creates a new connection and a new
  provider, so the user is logged out. There is no "remember me" and nothing is stored in the browser
  for the website login. How long a dropped connection is kept is framework behavior and was not
  checked.
- **Protected pages.** A page is guarded with the `Authorize` attribute. Five pages have it:
  `Components/Pages/Flashcards.razor`, `Components/Pages/GeneratePage.razor`,
  `Components/Pages/Leaderboard.razor`, `Components/Pages/ConnectedApps.razor` and
  `Components/Pages/Account.razor` (since 2026-12-22, see [[account-settings]]). A password change there
  does not end the user's other sessions: each lives in its own browser connection until it is reloaded or
  closed.
- **Not logged in: a full page request is redirected to `/login`.** Opening the address of a
  protected page directly (typing it, reloading, following an outside link) is an HTTP request that the
  authorization middleware checks against the page's `Authorize` attribute. The default authentication
  scheme is the cookie scheme set up in `Program.cs`; it finds no cookie and answers with a redirect to
  its login path, `/login`. Backed by: integration test
  (`Fiszki.Tests/Integration/OAuth/OAuthAvailabilityTests.cs` `TheWebsiteStillServesItsPages`, for
  `/connected-apps`) and Gherkin (`Fiszki.FunctionalTests/Features/Leaderboard.feature`, scenario
  "Leaderboard page requires login"). The Login page does not read a return address: after signing in
  it always opens `/flashcards` (`Components/Pages/Login.razor` `HandleLogin`).
- **Not logged in: navigation inside a live connection shows the default message.** When the user
  is already on the site and the router moves to a protected page without a new HTTP request, the
  routing component's authorization-aware route view decides. It defines no custom "not authorized"
  content and no redirect, so the framework's default message is shown (`Components/Routes.razor`
  `AuthorizeRouteView`). The menu hides the protected links from visitors, so this case is rare. Code
  only; the default text was not checked by running the application.
- **A full page load also ends a login.** Because the login lives in the connection and no cookie
  carries it, a logged-in user who reloads a protected page or types its address gets a new connection,
  is not logged in, and is sent to `/login`. Tests therefore open protected pages through the menu
  (`docs/TEST_SELECTORS.md`, section "Connected Apps Page").
- **Menu.** `Components/Layout/NavMenu.razor` shows Login when logged out and Flashcards, Generate,
  Leaderboard, Connected apps and Logout when logged in; the order is in [[site-navigation]].
- **Who is the user for the services.** Pages read the user id from the `NameIdentifier` claim and
  pass it to the services, see [[flashcard-ownership]]. If the claim is missing, pages show
  "Unable to determine current user." (the Flashcards and Connected apps pages) or ask the user to log
  in again (the Generate page).
- **Roles do nothing on the website.** The role is a claim, but no website code checks it: there is no
  role-based authorization, so an `Admin` and a `Basic` user can do the same in the browser. The only
  check of the role is outside the website: the MCP tool `get_user_flashcards` reads it from the
  database and lets an `Admin` read any user's flashcards, see [[mcp-flashcards-tool]] and [[user-entity]].

## Configuration and wiring

- **The default cookie scheme signs nobody in, but its redirect is used.** `Program.cs` adds cookie
  authentication as the default scheme, with login path `/login`, logout path `/logout` and an expiry
  (`ExpireTimeSpan`), and the pipeline calls the authentication and authorization middleware. No code
  signs a user in or out with this scheme, so no website cookie is ever written and the expiry has no
  effect. What the scheme does do is answer the challenge for a protected page with the redirect to
  `/login` described above.
- **The OAuth sign-in cookie is a second, separate scheme.** `OAuth/Setup/OAuthServerSetup.cs`
  `AddFiszkiOAuthServer` registers it through `OAuth/OAuthSignIn.cs` `AddOAuthSignInCookie` under the
  name `OAuthSignIn.Scheme`. It is not the default scheme. Only the OAuth sign-in page writes it, after
  checking the password with the same service as the Login page
  (`Components/Pages/OAuth/SignIn.razor` `SignInAsync`), and only the authorization endpoint and the
  consent page read it (`OAuth/Endpoints/AuthorizationEndpoint.cs` `HandleAsync`,
  `Components/Pages/OAuth/Consent.razor` `OnInitializedAsync`). It holds the user id and email, lasts
  `OAuthSignIn.Lifetime` without sliding renewal, and the authorization endpoint removes it when the
  account is gone or inactive. `CustomAuthStateProvider` never reads it, so:
  - signing in for an app does not log into the website (Gherkin
    `Fiszki.FunctionalTests/Features/OAuthAuthorization.feature`, scenario
    "Signing in for an app does not log into the website");
  - a website login does not skip the app's sign-in (same file, scenario
    "Logging into the website does not skip the sign-in for an app").
  The OAuth flow itself (endpoints, consent, tokens) is in [[oauth-authorization]].
- **The authentication middleware also runs OpenIddict.** The OAuth authorization server handles its
  requests inside the authentication step, so `Program.cs` puts the rate limiter before it
  (`UseRateLimiter`), together with the OAuth transport-security and availability checks
  (`OAuth/Setup/OAuthServerSetup.cs` `UseOAuthPagesTransportSecurity`, `UseOAuthAvailability`). See
  [[ci-cd-and-startup]] for the whole pipeline order.
- **Rendering.** `Components/App.razor` gives the routes and the page head interactive server
  rendering for every page except the ones marked `ExcludeFromInteractiveRouting` (`PageRenderMode`).
  Interactive rendering is what makes the per-connection state work. The two excluded pages, the OAuth
  sign-in and consent pages, render on the server without a connection, because only a plain HTTP
  response can set a cookie. The Register page also declares interactive rendering itself.

## Behavior worth knowing (code reading)

- **Tested:** the registration of the provider and its claims after signing in and out, on the real
  `Program` (`Fiszki.Tests/Integration/UserSessionRegistrationTests.cs`
  `SigningInAndOutThroughTheSession_ChangesTheStateBlazorReads`); the redirect of a protected page to
  `/login` (see above); the separation of the website login and the OAuth sign-in (the two Gherkin
  scenarios above). **Not tested:** the default "not authorized" message inside a connection, and the
  session ending on reload as such.
- **No list of sessions.** The logged-in users exist only inside their own connections' objects, so
  nothing can list or end another user's website login from the server side. Apps connected through
  OAuth are different: they are stored, and the user can list and disconnect them, see
  [[connected-apps]].

## Discrepancies

- **Bearer tokens for the website.** The historical API plan (api-plan.md in the old `.ai` folder)
  describes bearer tokens (JWT) with an expiry, sent with every request, and endpoints for registering,
  logging in and deleting the account. The website's own login has none of them. The code wins. Tokens
  now exist only for outside apps, issued by the OAuth server ([[oauth-authorization]]), not for the
  website's pages.
- **Code comments call the cookie setup unused.** `Program.cs` says the cookie authentication is "not
  used by custom provider but can stay for future", and that the cookie middleware is "harmless even if
  unused". The tested behavior is that the default cookie scheme sends visitors of protected pages to
  `/login` (`Fiszki.Tests/Integration/OAuth/OAuthAvailabilityTests.cs` `TheWebsiteStillServesItsPages`,
  whose assertion says "protected pages still send visitors to /login"). The comments are out of date
  for that part; it is true that no code signs in with this scheme.

## Related

- [[user-registration]]
- [[user-login-and-logout]]
- [[user-entity]]
- [[flashcard-ownership]]
- [[application-layers]]
- [[site-navigation]]
- [[oauth-authorization]]
- [[connected-apps]]
- [[ci-cd-and-startup]]
