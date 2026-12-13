# Design

## Context

`Components/Pages/AboutTechnicalities.razor` is static markup: Bootstrap cards and lists, a small `<style>`
block, no code block, no injected services, and no `data-testid` attributes. No test reads its content. The
functional tests reach it only through the side menu label "About Technicalities"
(`Fiszki.FunctionalTests/Features/Navigation.feature`), which this change does not touch.

What is wrong on the page today is listed claim by claim in the wiki's `features/information-pages`
("About Technicalities" table). That table is the starting checklist. Claims about the Azure resources
cannot be checked from the repository. The owner reviewed them against the live resources, read-only, while
this change was being planned. The details stay out of the repository on purpose (see D3).

The GitHub repository is public. This design, the specs and the wiki are as public as the page.

## Goals / Non-Goals

**Goals:**
- Every statement on the page is true for the code, the pipeline and the hosting at the time of the change.
- A technical reader sees the current shape of the system: two applications, the OAuth server, the MCP
  tools, the tests and when they run.
- Keep the page's look: same sections, cards, icons and styles.

**Non-Goals:**
- A visual redesign, diagrams or new components.
- Turning the page into user documentation. Connecting an AI assistant stays in the README, and the page
  shows no endpoint addresses.
- Any automated check of the page's wording (see D5).

## Decisions

### D1. Rewrite the text inside the existing structure

The seven sections keep their order (spec "Sections of the overview"). The OAuth server and the MCP server
are folded into the existing sections instead of a new one. Technology Stack grows from three cards to four:
Frontend, Backend, AI Integration, and a new **Authorization & AI Assistants** card. The four cards use
`col-md-6 col-xl-3`, so they show 2 × 2 on medium and large screens and in one row on extra-large ones.

- *Alternative: a new "OAuth & MCP" section.* Rejected. It would break the fixed section order the spec sets,
  and it would split the architecture story across two places.

### D2. Content per section

Every item below is checked against the code or the workflow. Items the wiki lists as false and that do not
appear here are removed.

| Section | Keep | Change | Add |
|---|---|---|---|
| Header | title, icon | lead: plain description instead of "cutting-edge, intelligent, scalable" | |
| Project Overview | AI generation, sign-in, responsive design; Polish vocabulary purpose; goals ".NET 10", "CI/CD automation", "code quality & testing", "Azure" | "Interactive learning sessions" becomes manual creation and the flashcard list with flipping; "Progress tracking" becomes "I learned it" archiving with a learning progress percentage; goal "Scalable cloud-native architecture" becomes "Layering enforced by tests" | leaderboard with points; access from AI assistants (Claude, VS Code) through MCP |
| Stack: Frontend | Blazor Server, Bootstrap 5, Bootstrap Icons, Razor Components | "ASP.NET Core 8" becomes ASP.NET Core 10 | MudBlazor component library |
| Stack: Backend | .NET 10, EF Core, PostgreSQL, FluentValidation, DI | | hashed passwords (BCrypt) |
| Stack: AI Integration | OpenRouter (LLM gateway), structured JSON (JSON schema response format) | "Background jobs" becomes in-memory generation jobs with progress polling; "Resilient AI calls" becomes placeholder cards when the AI call fails; "Cost optimization" becomes token usage logging | |
| Stack: Authorization & AI Assistants (new) | | | OpenIddict (OAuth 2.1 server, authorization code with PKCE, consent); Model Context Protocol C# SDK (Streamable HTTP); MCP Apps views; JWT access tokens with scopes |
| System Architecture | layers 1 to 3 | layer 4 (OpenRouter): "retry logic" becomes HTTP errors mapped to typed exceptions, with the placeholder fallback | 5. OAuth 2.1 authorization server in the website: sign-in, consent, Connected apps to disconnect, client metadata documents, rate-limited authorization requests (no numbers); 6. MCP server as a second application: read-only tools `get_leaderboard` and `get_user_flashcards` with views, accepting the website's tokens, on the same services and database |
| Patterns box | Dependency Injection, Async/Await | "Clean Architecture" becomes layered architecture verified by architecture tests (ArchUnitNET); "CQRS" becomes command objects; "Exception Handling" becomes typed service exceptions | interface-based services. "Repository Pattern" is removed |
| CI/CD: Build | SDK setup, restore, Release build | "Artifact generation" becomes separate publish artifacts for the website and the MCP server (main only) | |
| CI/CD: Unit stage | xUnit service and validation tests, TRX results | renamed "Unit, integration & architecture tests"; "Code coverage analysis" becomes coverage collection | MCP server tests, in-memory integration tests of both applications, architecture rules |
| CI/CD: E2E stage | Playwright, test mode, in-memory database, real user flows | "Test artifacts and screenshots" becomes test results (TRX) and application logs on failure (the tests take no screenshots) | runs for pull requests into `main` only; SpecFlow (Gherkin) scenarios |
| CI/CD: Deployment | website deployment to Azure Web App after a push to `main` once all checks pass | | MCP server deployed only when its code, the shared layers or the workflow changed, or on a manual request. Production slot, migrations, zero-downtime, health check and rollback are removed |
| CI/CD: Triggers | | rewritten: pull request into `main` runs build, unit & architecture tests and browser tests; push to `main` runs build and tests, then deploys (the browser tests already passed on the up-to-date pull request); other branches run build and tests; manual run redeploys the MCP server on demand | |
| CI/CD: Testing strategy box | unit tests, E2E, test environment, browser automation | "Integration Tests: database interactions with EF Core" becomes in-memory hosting of both applications; "Coverage Reports: quality metrics and gate validation" becomes coverage collected on every run, without a gate | architecture tests |
| Azure Cloud Deployment | Azure App Service, Azure Database for PostgreSQL, .NET 10, encrypted database connections, automated backups, environment-specific configuration, Application Insights monitoring | tables list roles, not settings: App Service hosts the website and, as a separate app, the MCP server; HTTPS only | |
| Development Practices | async/await, logging & monitoring | "Clean Code", "SOLID", "Comprehensive error handling" and "Security best practices" become concrete items | spec-driven development with OpenSpec; agent-maintained project wiki; architecture rules as tests; pull requests with required checks before `main`; security: hashed passwords, OAuth 2.1 with PKCE, read-only scoped access for AI assistants |
| Quality Assurance | unit tests, integration tests, functional test automation | "Code quality gates" becomes required status checks before merging; "Performance monitoring" becomes production monitoring with Application Insights | architecture tests. "Security scanning" is removed |

In the Azure section, these lines are removed: service name, deployment slot, scaling, certificate type,
database version, connectivity, custom domain, connection pooling, health checks and zero-downtime.

### D3. Name services, never their setup

The Azure section says which service hosts what. It does not say how anything is set up (spec "No
operational details"). The same rule holds for this change's artifacts, the wiki and the commit messages:

- **The repository records no live Azure details.** Plan, operating system, region, size, network, domain,
  slots, app settings and secret names stay out. Removed infrastructure claims are removed
  whether they were true or not, and nothing in the repository says which were true, because "claim X was
  false" would itself disclose the setup.
- **Security limits are not stated.** The OAuth rate limit is mentioned without its value or window.
- **Endpoint addresses are left out.** The MCP server's address is documented in the README for users who
  connect an assistant. The overview page does not need it.
- **Application Insights stays.** The owner confirmed it on the live resources, and naming the monitoring
  service reveals nothing about the setup. The code has no Application Insights package, so the wiki ingest
  must record this claim as "not checkable in the repository" rather than "false".

### D4. Describe the pipeline after #38

The CI/CD section describes the workflow from change `run-functional-tests-only-on-pull-requests`: browser
tests on pull requests only. Implementation starts from `main` after that change is merged. If it is not
merged by then, the section describes whatever `.github/workflows/ci-cd.yml` on `main` does at that point,
and the spec scenario "When the browser tests run" is adjusted first.

### D5. Verify by review, not by a content test

The page has no logic. Checks:
- the build;
- the existing `Navigation.feature` scenarios (the menu label is unchanged);
- the page opens with and without a login in a local run;
- a review of the rendered page against each spec scenario;
- a search of the markup for every removed claim.

- *Alternative: a bUnit test.* Rejected. It needs a new test dependency, and asserting prose on a static page
  breaks on every wording change.
- *Alternative: a Playwright scenario checking the text.* Rejected for the same reason. The wiki's verdict
  table, refreshed at archive, is the cheaper guard against drift.

### D6. Website deploy: stop the implicit `success()`

The `deploy` job has `needs: [required-status-check]` and the condition `github.event_name == 'push' &&
github.ref == 'refs/heads/main' && needs.required-status-check.result == 'success'`. That condition has no
status function, so GitHub Actions evaluates it as `success() && …`. `success()` is false when **any**
upstream job of the run was skipped, including jobs the deploy only depends on indirectly. Since PR #38,
`functional-tests` is skipped on every push, so the deploy is always skipped. The first run on `main` after
that merge shows this: functional tests skipped, required status check passed, website deploy skipped.
`deploy-mcp` was not affected, because its condition starts with `always()`.

The condition becomes `!cancelled() && <the same three checks>`. `required-status-check` already decides
whether a push is good enough to deploy (build and unit tests succeeded, functional tests skipped or
succeeded), so the deploy relies on that check alone.

- *`!cancelled()` instead of `always()`*: a cancelled run deploys nothing, even if its status check had
  passed before the cancellation.
- *Alternative: drop `functional-tests` from the status check's `needs`.* Rejected. The check must still
  wait for the browser tests on a pull request.

## Risks / Trade-offs

- [The page drifts again as features change.] → The wiki page `features/information-pages` lists this page
  and the code it describes as sources, so `wiki/tools/lint` marks it stale on the next change. The ingest
  then re-checks the verdicts.
- [A later edit adds operational details back.] → The spec requirement "No operational details" makes that a
  spec violation that review can point to.
- [The README still contains claims this change removes from the page.] → Accepted for now. A separate
  change fixes the README.
- [The first deploy after the fix ships two merged changes at once (#38's workflow, #39's register form) in
  addition to this one.] → Accepted. Each of them already passed its own browser tests on its pull request.
- [Fewer Azure details make the page look thinner.] → Accepted. Accuracy and non-disclosure come first, and
  the new OAuth and MCP content adds more substance than the removed lines took away.

## Migration Plan

Ship through the normal pipeline: a pull request with browser tests, then the merge. With D6 the push to
`main` deploys the website, carrying everything merged since PR #38. The MCP server is redeployed as well,
because the workflow file is one of its inputs; its code does not change.

Rollback: revert the commit. Reverting D6 alone would stop website deploys again, so revert the page text
on its own if only the text is the problem.
