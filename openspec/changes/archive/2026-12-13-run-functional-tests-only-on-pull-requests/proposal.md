# Proposal

## Why

The browser (functional, Playwright) tests run twice for every change: on the pull request, and again on
the push to `main` that the merge creates. The second run tests code that has already passed: the
repository's `main-merge` ruleset lets a pull request merge only when it is up to date with `main` and its
functional tests passed on its last commit, so what lands on `main` is exactly what was tested. The repeat
run only delays the production deploy, which waits for it, and spends CI minutes and calls to the real AI
model, since that job runs with a real OpenRouter key.

## What Changes

- The **Functional Tests (E2E)** job runs only for pull requests into `main`: when one is opened, gets new
  commits or is reopened. It no longer runs on the push to `main` after a merge. Pushes to other branches
  and manual runs still skip it, as today.
- The **Required Status Check** still demands successful functional tests on a pull request, and accepts
  them as skipped on every push, `main` included.
- After a push to `main`, the website deploy (and the MCP server deploy, when its inputs changed) waits only
  for the build, the unit tests (unit, MCP server and architecture test projects) and the status check.
- The pipeline's reliance on the `main-merge` ruleset becomes an explicit, stated requirement: changes reach
  `main` only through pull requests that are up to date and whose functional tests passed. The ruleset
  already does this; this change does not modify repository settings.
- `README.md` stops describing a second E2E gate before deployment ("Gate 2 - Pre-Deployment Validation").
- Unchanged: the build and the unit tests still run on `main`, because they produce and check the
  artifacts that are deployed; manual runs, feature-branch pushes and the MCP server change detection keep
  their current behavior.

## Capabilities

### New Capabilities
- `ci-cd-pipeline`: when the pipeline runs its test jobs, what the required status check accepts for each
  kind of run, what a production deployment waits for, and the repository rules it relies on.

### Modified Capabilities
_None._

## Impact

- `.github/workflows/ci-cd.yml`: the `functional-tests` job condition and the `required-status-check`
  script. No other job changes.
- `README.md`: the CI/CD Pipeline section (double-gate strategy, trigger strategy, deployment steps).
- No application code, no tests and no repository settings change.
- Wiki: `architecture/ci-cd-and-startup` (and the About Technicalities verdicts in
  `features/information-pages`) are refreshed by the wiki ingest when the change is archived.
- Risk: the guarantee depends on the `main-merge` ruleset. If its pull-request requirement, its required
  functional-test check or its "up to date before merging" policy were turned off, code could reach
  production without browser tests. The design records how to check this.
