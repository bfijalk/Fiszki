# Design

## Context

One workflow, `.github/workflows/ci-cd.yml`, runs on every push, on pull requests into `main` and by hand.
Its jobs that matter here:

- `functional-tests` runs when `github.event_name == 'pull_request'` **or** on a push to `main`. It starts
  the website in test mode with a real OpenRouter key and runs the Playwright tests.
- `required-status-check` (`needs: [build, unit-tests, functional-tests]`, `if: always()` for pull requests
  and pushes) fails unless build and unit tests succeeded; for a pull request **or a push to `main`** it also
  requires functional tests to have succeeded, and for other pushes it accepts them as skipped.
- `deploy` (website) needs a successful status check on a push to `main`; `deploy-mcp` needs build, unit
  tests, the status check and the change detection.

Repository rules, read with `gh api` on 2026-12-12 and read again unchanged when the change was applied
(task 1.1, 2026-12-12; ruleset id 9194144). They are not stored in the repository:

- Ruleset `main-merge` (active, **no bypass actors**) on `refs/heads/main`: a pull request is required;
  required status checks `🎭 Functional Tests (E2E)` and `🛡️ Required Status Check` with
  `strict_required_status_checks_policy: true` (the branch must be up to date before merging); no force
  pushes; no deletion. Merge, squash and rebase merges are allowed.
- Legacy branch protection on `main` requires the same two checks with `strict: false` and
  `enforce_admins: false`. Rules from the ruleset and the branch protection add up, so the stricter
  ruleset applies.

Because a pull request must be up to date with `main` and its checks must pass on its latest commit, the
tree that a merge, squash or rebase puts on `main` is the tree its functional tests ran on. See
proposal.md for why the second run is dropped.

## Goals / Non-Goals

**Goals:**
- Run the browser tests once per change, on the pull request, and deploy from `main` without repeating them.
- Keep every other job, trigger and deployment condition as it is.
- Make the dependency on the repository ruleset explicit and checkable.

**Non-Goals:**
- Skipping the build or the unit test jobs on `main`: the build produces the artifacts that are deployed,
  and the unit test jobs are cheap.
- Changing repository settings (the ruleset already enforces what the pipeline relies on).
- Running the browser tests against the deployed production site (a post-deploy smoke test).
- Cleaning up the legacy branch protection, which the ruleset supersedes.

## Decisions

### D1. Functional tests run on `pull_request` events only

The `functional-tests` condition becomes `github.event_name == 'pull_request'`. The `pull_request` trigger
keeps its default activity types (opened, synchronize, reopened), so every new commit on a pull request is
tested.

- *Alternative: run only when a pull request is opened* (a literal reading of "when the pull request is
  created"). Rejected: the ruleset requires the functional-test check on the pull request's **latest**
  commit, so a commit pushed after opening would never get the check and the pull request could not be
  merged.
- *Alternative: also run on `main` when the merge was not up to date.* Not needed: the ruleset makes that
  case impossible.

### D2. The status check accepts skipped functional tests on every push

The status check script decides by event, not by branch:

- `pull_request`: build, unit tests and functional tests must all be `success`.
- `push` (any branch, `main` included): build and unit tests must be `success`; functional tests must be
  `skipped` (or `success`, which a push can no longer produce but is harmless); `failure` or `cancelled`
  fails the check.

The special case "push to `main` must have run the functional tests" is removed. The `if:` of the job stays
as it is, so manual runs still have no status check, and `deploy-mcp` keeps its manual-run path through
build and unit tests.

### D3. Rely on the ruleset instead of a check in the pipeline

The pipeline does not verify, on a push to `main`, that the merged pull request had green functional tests.

- *Alternative: a guard job on `main`* that asks the GitHub API for the pull request of the pushed commit
  and for the conclusion of `🎭 Functional Tests (E2E)` on that pull request's head, and blocks the deploy
  otherwise. Rejected for now: it adds API calls, a token permission and failure modes (rebase merges,
  several pull requests per commit) to guard against a ruleset that has no bypass actors. The spec
  requirement "Main receives only up-to-date, tested pull requests" states the rule, and the tasks include
  checking the ruleset with `gh api`.

### D4. Documentation says what the pipeline does

`README.md` replaces the "Double-Gate Validation Strategy" (whose Gate 2 re-runs the E2E tests before
deployment) and the "Main Branch Merge: Full double-validation" line with: browser tests gate the pull
request; a merge to `main` builds, runs the unit test jobs and deploys. It names the ruleset as the reason
the second run is not needed. The wiki is refreshed by the ingest at archive time, not by hand.

## Risks / Trade-offs

- [The ruleset is weakened or removed later, e.g. its "up to date" policy is turned off] → code that was
  never browser-tested in its merged form could be deployed. Mitigation: the requirement in the spec, the
  note in `README.md`, and the `gh api repos/<owner>/<repo>/rulesets` check in the tasks; D3's guard job is
  the fallback if this ever becomes a real concern.
- [Behavior that differs only in the Release build on `main`] → functional tests always ran on a Debug
  build in test mode, on pull requests and on `main` alike, so dropping the `main` run loses no coverage of
  the Release build.
- [A flaky browser test now blocks only the pull request] → this is the intended place for it; previously a
  flake on `main` blocked a deploy of code that had already passed.
- [The first push to `main` after this change skips the browser tests] → it is the merge of this change's
  own pull request, which ran them; nothing else changes on that run.

## Migration Plan

1. Merge through a pull request as usual; that pull request still runs the browser tests (the condition
   change does not affect `pull_request` events).
2. On the resulting push to `main`, check in the Actions run that `Functional Tests (E2E)` is skipped, the
   status check passes and the website deploy runs.
3. Rollback: revert the workflow change; the push to `main` then runs the browser tests again before
   deploying. No repository setting needs to change in either direction.
