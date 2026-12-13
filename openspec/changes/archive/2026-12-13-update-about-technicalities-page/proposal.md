# Proposal

## Why

The About Technicalities page (`/about-technicalities`) was last changed with the .NET 10 upgrade (#22). Since
then the application gained a leaderboard with points, "I learned it" archiving with a learning progress
percentage, an OAuth 2.1 authorization server with a Connected apps page, an MCP server for AI assistants,
architecture tests and a pipeline that runs the browser tests on pull requests only. None of this is on the
page. The page also states things that were never true, as the wiki's `features/information-pages` verdict
table records: "ASP.NET Core 8", a Repository Pattern, retry logic, "interactive learning sessions",
database migrations, health checks and automated rollback in the deployment, among others. Readers of this
page are technical, so a wrong claim costs more credibility than a missing one.

The website has also not been deployed since PR #38. In the first run on `main` after that merge, the
browser tests were skipped as intended, but the website deploy was skipped with them. The CI/CD section this
change writes says that a push to `main` deploys the website, and it has to be true.

## What Changes

- The page describes the application as it is today: its features, technology stack, architecture, test and
  delivery pipeline, hosting, and development practices. The layout, section order, styling and the menu
  label "About Technicalities" stay.
- New content:
  - the leaderboard with points;
  - archiving with the learning progress percentage;
  - the OAuth 2.1 authorization server: sign-in, consent and Connected apps;
  - the MCP server as a second application sharing the service and data layers: its two read-only tools and
    their views;
  - MudBlazor and OpenIddict in the stack;
  - the architecture tests;
  - the MCP server and architecture test projects in the pipeline;
  - browser tests on pull requests only;
  - the conditional MCP server deploy;
  - spec-driven development with OpenSpec and the agent-maintained project wiki.
- Corrected or removed claims, each replaced by what the code, the workflow or the hosting really does, or
  dropped:
  - "ASP.NET Core 8";
  - "Interactive learning sessions";
  - "Progress tracking";
  - the Clean Architecture, CQRS and Repository Pattern claims;
  - retry logic, "resilient AI calls" and token cost optimization;
  - "background jobs";
  - integration tests against the database;
  - coverage "quality gates";
  - migrations, zero-downtime, health checks and rollback in the deployment;
  - "manual dispatch: on-demand deployment";
  - the trigger strategy;
  - security scanning and performance monitoring;
  - "scalable cloud-native architecture".
- The hosting section names the Azure services and what each one is for, and nothing about how they are set
  up. All plan, scaling, network, domain, slot and deployment-strategy statements are removed, whether or not
  they are true. The page shows no operational details: no hosting plans, no resource configuration, no
  application settings or secret names, no security limits such as rate-limit numbers.
- **Website deploy fix.** The `deploy` job in `.github/workflows/ci-cd.yml` runs again after a push to `main`
  once the required status check passed, even though the browser tests were skipped on that push. This
  restores what change `run-functional-tests-only-on-pull-requests` specifies ("Production deployment does
  not repeat the functional tests"), so it changes no requirement.

## Capabilities

### New Capabilities
- `about-technicalities-page`: what the public technical overview page presents, that every statement on it
  is backed by the code, the workflow or the hosting, and that it discloses no operational details.

### Modified Capabilities
_None._ `site-navigation` keeps owning how the page is reached and its menu label; nothing about the menu
changes.

## Impact

- `Components/Pages/AboutTechnicalities.razor`: content of every section. The route, the page title and the
  styling stay. No other page, service or test changes.
- `.github/workflows/ci-cd.yml`: the `deploy` job condition only. The merge of this change is the first
  website deploy since PR #38, so it also ships the website changes merged since then (PR #39). The workflow
  file is one of the MCP server's deploy inputs, so the MCP server is redeployed too, with unchanged code.
- Functional tests: none change. `Fiszki.FunctionalTests/Features/Navigation.feature` relies only on the menu
  label, which stays.
- Ordering: the CI/CD section describes the pipeline after change `run-functional-tests-only-on-pull-requests`
  (PR #38), so this change is implemented on top of `main` once that change is merged.
- Wiki: `features/information-pages` (the About Technicalities verdict table) is refreshed by the wiki ingest
  when this change is archived.
- Out of scope:
  - `README.md`, which repeats some of the same deployment claims and is a separate change;
  - the Home, How to Start and Examples pages;
  - any change to Azure resources or repository settings.
