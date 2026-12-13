# Tasks

## 1. Start from the current pipeline

- [x] 1.1 Confirm that change `run-functional-tests-only-on-pull-requests` (PR #38) is merged and create the working branch from an up-to-date `main` (design D4). Verify that `main` contains the merge and that the `functional-tests` job in `.github/workflows/ci-cd.yml` has `if: github.event_name == 'pull_request'`. If the PR is not merged, stop and adjust the spec scenario "When the browser tests run" to the workflow on `main` before writing the CI/CD section.

## 2. Rewrite the page content

All edits are in `Components/Pages/AboutTechnicalities.razor`. Keep the route, the `<PageTitle>`, the section order, the card markup and the `<style>` block.

- [x] 2.1 Rewrite the header lead and the Project Overview as in design D2: the feature list, the Polish vocabulary purpose, and the goal "Layering enforced by tests". Verify:
  - the feature list names marking flashcards as learned with the learning progress percentage, the leaderboard with points, and access from AI assistants (spec "Features the application has");
  - `grep -nE "Interactive learning sessions|cutting-edge|Scalable cloud-native"` on the page finds nothing.
- [x] 2.2 Rewrite Technology Stack as four cards (Frontend, Backend, AI Integration, Authorization & AI Assistants) with `col-md-6 col-xl-3`, using the content from design D1 and D2. Verify:
  - every package or version named is in a `.csproj` (`grep -h PackageReference $(git ls-files '*.csproj')`);
  - the target framework is `net10.0`;
  - `grep -nE "ASP\.NET Core 8|Resilient AI calls|Cost optimization|Background jobs"` finds nothing.
- [x] 2.3 Rewrite System Architecture as in design D2: layers 1 to 4 corrected, layer 5 the OAuth authorization server, layer 6 the MCP server, and the patterns box. Verify:
  - the text covers the three scenarios of spec "Both applications in the architecture";
  - the tool names match `Fiszki.McpServer/Tools/FiszkiTools.cs`;
  - `grep -nE "Repository Pattern|CQRS|retry logic|Clean Architecture"` finds nothing.
- [x] 2.4 Rewrite CI/CD Pipeline (stages, triggers, testing strategy box) as in design D2 and D4. Verify:
  - each stated trigger and condition matches a job's `if:` in `.github/workflows/ci-cd.yml` (`build`, `unit-tests`, `functional-tests`, `deploy`, `changes`, `deploy-mcp`);
  - `grep -niE "migration|rollback|health check|zero-downtime|screenshots|manual dispatch|production slot"` over the CI/CD section finds nothing (spec "Pipeline description matches the workflow"). The data access layer's true "code-first migrations" stays.
- [x] 2.5 Rewrite Azure Cloud Deployment so it lists roles, not settings (design D2 and D3). Verify:
  - it names App Service (website, and the MCP server as a separate app), Azure Database for PostgreSQL and Application Insights;
  - `grep -niE "auto-scale|private endpoint|managed certificates|custom domain|15\+|deployment slot|service name|pooling|health checks"` finds nothing.
- [x] 2.6 Rewrite Development Practices and Quality Assurance as in design D2. Verify:
  - each item points to something in the repository: `openspec/`, `wiki/`, `Fiszki.ArchitectureTests/`, the test projects, the workflow's required status check, `BCrypt` and OpenIddict usage;
  - `grep -niE "security scanning|performance monitoring|SOLID|clean code|quality gates"` finds nothing.
- [x] 2.7 Review the whole page for operational details (spec "No operational details", design D3). Search the page for the actual values of the live resources: plan, region, operating system, host names, setting and secret names, and the OAuth limit values in `OAuth/Setup/OAuthServerSetup.cs`. The implementer knows these values; they are deliberately not written in this file. Verify that none of them appears. Then read the rendered text once for anything a search cannot catch: plan, size, network, domain, slot, app setting, secret name, limit value or endpoint address.

## 3. Website deploy after a push to main

- [x] 3.1 In `.github/workflows/ci-cd.yml`, change the `deploy` job condition to `!cancelled() && github.event_name == 'push' && github.ref == 'refs/heads/main' && needs.required-status-check.result == 'success'` (design D6). Verify:
  - the workflow still parses as YAML;
  - the condition gives the intended result in each case: push to `main` with a successful status check runs; push to `main` with a failed status check is skipped; pull request is skipped; push to another branch is skipped; cancelled run is skipped.
- [x] 3.2 After the merge, verify in the run for the push to `main` that `Deploy to Azure (main)` runs and succeeds while `Functional Tests (E2E)` is skipped. Then verify that the live website's `/about-technicalities` shows the new content.
  - Done: run 49089175432 for the push of PR #40 to `main` skipped `Functional Tests (E2E)` and `Deploy to Azure (main)` succeeded; the live `/about-technicalities` answers 200 and shows the new content (the Authorization & AI Assistants card, Enforced Boundaries, the MCP tool names).

## 4. Check the result

- [x] 4.1 Build the solution with `dotnet build Fiszki.sln -c Release` and verify 0 errors.
- [x] 4.2 Run the website in test mode (`dotnet run --project Fiszki.csproj --environment Test`). Verify:
  - `/about-technicalities` answers 200 without a login, with the title "About Technicalities - Fiszki";
  - the seven section headings appear in the spec order;
  - after logging in the page looks the same;
  - in a browser, the four stack cards show 2 × 2 at a medium width and in one row at an extra-large width (spec "Page open to every visitor", "Sections of the overview").
- [x] 4.3 Walk through every scenario of `specs/about-technicalities-page/spec.md` against the rendered page and verify each one holds. Record any scenario that needed a wording fix.
  - All scenarios hold. Wording fixes made during the walk-through, under "Only claims the application backs":
    - layer 4 said AI errors were "mapped to clear messages for the user", but the user sees placeholder cards and no error. It now says HTTP errors become typed exceptions and generation falls back to placeholders. Design D2 is corrected to match.
    - "Token usage logged for every generation" now reads "for every AI response", because failed calls log no usage.
    - "MCP server deployed when the workflow changed" now reads "the build setup", because the change detection also covers the build configuration files.
- [x] 4.4 Check this change's own artifacts and the commit message for operational details (design D3). Use the same search as task 2.7 over `openspec/changes/update-about-technicalities-page/`. Verify that no live resource value appears and that nothing says which of the removed infrastructure claims were true (design D3).
- [x] 4.5 Open the pull request. Verify that its run passes `Functional Tests (E2E)`, including the `Navigation.feature` scenarios that use the menu label, and `Required Status Check`, and that `Deploy to Azure (main)` is skipped for the pull request.

## Workflow follow-up

- Archive the change after the merge, once task 3.2 is done: sync the new `about-technicalities-page` spec into `openspec/specs/` and move the change to the archive.
- As the last step of the archive, run the wiki ingest in its "After archive" mode. `features/information-pages` is expected to change: its About Technicalities verdict table gets rebuilt for the new text. Record "Application Insights monitoring" as not checkable in the repository, not as false (design D3). Do not write any Azure setup details into the wiki.
- Separate follow-up, not part of this change: the README's Deployment section repeats several of the removed claims.
