# Design

## Context

Every page runs in interactive server mode (`Components/App.razor`, `PageRenderMode`), and
`Components/Pages/Register.razor` also declares `@rendermode InteractiveServer`. Pages are prerendered: the
server sends finished HTML, then `blazor.web.js` connects to the server (a `POST _blazor/negotiate`, then
a WebSocket) and the page starts handling events. The Register fields are plain `<input>` elements with
`value="@field"` and `@oninput` handlers. An `input` event fired before the connection exists is not sent
to the server, and when the page becomes interactive its first render replaces the prerendered form with
one built from the component's empty fields, clearing what was typed (observed locally).
The project targets `net10.0`, so `ComponentBase.RendererInfo.IsInteractive` (available since .NET 9) is
`false` while prerendering and `true` once the page runs on the connection.

Playwright's `FillAsync` and `ClickAsync` wait until the element is visible, enabled and editable (up to
the scenario timeout, 7 s in CI), so a disabled field makes the test wait instead of typing into the gap.

## Goals / Non-Goals

**Goals:**
- Close the gap on the page itself, so real users and every test that registers benefit.
- A functional scenario that reproduces the gap on every run, not only on a slow runner.

**Non-Goals:**
- Changing the Login page, the OAuth pages or other pages; the same gap is harmless there (see
  proposal.md, out of scope).
- Making Back to Login work before the page is ready: its click handler also needs the connection, but
  clicking it early only does nothing and loses no data.
- Removing the fixed waits in the `RegisterPage` page object.

## Decisions

**D1. Disable the form until `RendererInfo.IsInteractive`.** The three inputs get
`disabled="@(!RendererInfo.IsInteractive)"`; the Register button gets
`disabled="@(_isSubmitting || !RendererInfo.IsInteractive)"`. Prerendered HTML then carries `disabled`,
and the first render on the connection removes it.
Alternatives:
- *Only fix the test* (wait for network idle or a fixed delay before typing): leaves the user bug, and
  network idle does not cover the WebSocket, so it is still a guess.
- *Turn off prerendering for the page*: the page would be empty until it connects, and the render mode is
  chosen app-wide in `App.razor`, so a per-page exception adds a second mechanism for one page.
- *Copy the typed values into the component before the first interactive render (JS interop)*: more
  code, a JS dependency and a timing problem of its own, to fix something that disabling prevents.

**D2. A readiness marker is not added.** The `disabled` state already is the observable signal; tests wait
on it through Playwright's actionability checks, so no `data-ready` attribute or test-only hook is needed.

**D3. Regression scenario with a delayed connection.** A new scenario in `Register.feature` registers a
Playwright route on `**/_blazor/negotiate*` that holds the request for about 3 s before continuing it,
then opens `/register` directly (as the OAuth step does). It checks that the three fields and the Register
button are disabled, fills a unique email (`register-{guid}@example.com`) and a valid password as soon as
the email field is enabled, clicks Register and expects to leave `/register` for the home page as a
logged-in user. The route is removed when the scenario ends. The step asserts the route actually held a
request, so a changed URL pattern fails the scenario instead of letting it pass without testing the gap.
Alternative: a component test with bUnit; the project has no bUnit, and the gap exists only between a real
browser and the server.

**D4. No change to `OAuthSteps`.** `GivenIHaveANewFiszkiAccount` already fills with `FillAsync`, which now
waits for the enabled field; it stays as it is and is the second proof of the fix in CI.

## Risks / Trade-offs

- [The negotiate URL differs from `_blazor/negotiate`] → the scenario asserts the route was hit (D3); the
  implementer confirms the URL in the browser's network log before writing the step.
- [The connection never comes up (blocked WebSocket, server down)] → the form stays disabled; today the
  user could type but registration would fail with an empty email, and Blazor's reconnect UI is shown in
  both cases.
- [A slow runner takes longer than the 7 s scenario timeout to connect] → the fill fails with a clear
  "element is not enabled" timeout instead of a misleading empty-email failure, which points at the real
  cause.
- [Autofill before the page is ready] → browsers do not autofill disabled fields; they fill them, or the
  user picks the suggestion, once enabled, which then reaches the page.

## Migration Plan

No data or configuration change. Deploy with the next merge to main; roll back by reverting the commit.
