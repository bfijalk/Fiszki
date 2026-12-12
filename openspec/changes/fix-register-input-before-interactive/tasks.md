# Tasks

## 1. Register page

- [x] 1.1 In `Components/Pages/Register.razor` add `disabled="@(!RendererInfo.IsInteractive)"` to `email-input`, `password-input` and `password-confirm-input`, and change the Register button to `disabled="@(_isSubmitting || !RendererInfo.IsInteractive)"`; leave `back-to-login-button` as it is (design D1); verify `dotnet build` succeeds and, in the running app with the browser's network throttled, that the fields and the button are disabled until the page connects, then enabled, and that registering a new email right after that logs in and opens the home page
- [x] 1.2 Add to the Register section of `docs/TEST_SELECTORS.md` that `email-input`, `password-input`, `password-confirm-input` and `register-button` are disabled until the page is ready, so tests wait for them to be enabled rather than using fixed delays; verify the note names exactly those four test ids

## 2. Functional test

- [x] 2.1 Open `/register` in the running app and confirm in the browser's network log the URL of the request that starts the connection (expected `POST /_blazor/negotiate?negotiateVersion=1`), so the route pattern in 2.2 matches it (design D3, first risk); verify by recording the observed URL in the step's comment
- [x] 2.2 Add the scenario "Typing right after the page becomes ready creates the account" to `Fiszki.FunctionalTests/Features/Register.feature`, with steps in `RegisterSteps.cs`: hold the connection request for about 3 s with a Playwright route, open `/register` directly, assert the route held a request and that the three fields and the Register button are disabled, fill a unique `register-{guid}@example.com`, `Secret123` and the same confirmation as soon as the email field is enabled, click Register and assert the URL leaves `/register` and `nav-logout` is visible (design D3); verify the scenario passes locally, fails when 1.1 is temporarily reverted (it then fails at the disabled-form check, because the email field is enabled before the page is ready), and commit the regenerated `Register.feature.cs`
- [x] 2.3 Leave `OAuthSteps.GivenIHaveANewFiszkiAccount` unchanged (design D4) and run the OAuth and Connected apps scenarios locally 5 times in a row (`dotnet test --filter "FullyQualifiedName~ConnectingAnAppWithOAuth|FullyQualifiedName~ConnectedApps"`); verify all runs pass

## 3. Integration checks

- [x] 3.1 Run `dotnet test` for `Fiszki.Tests` and `Fiszki.ArchitectureTests`, and the whole functional suite the way CI does (`TestMode=true`, launch profile); verify no regressions, in particular in `Register.feature` "Password mismatch shows message"; the AI generation scenarios need an OpenRouter API key and may fail locally without it, so state which scenarios failed and why
- [ ] 3.2 Open a pull request from `fix-register-input-before-interactive` to main and verify its Functional Tests (E2E) job passes on the first attempt

## Workflow follow-up

- Archive the change after review; wiki-ingest runs last in archive mode (see `openspec/config.yaml`),
  which also refreshes rule 4 of the wiki page `user-registration`.
