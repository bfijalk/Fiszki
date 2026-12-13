# Tasks

## 1. Confirm the repository rule the pipeline relies on

- [x] 1.1 Read the `main-merge` ruleset with `gh api repos/{owner}/{repo}/rulesets` and `gh api repos/{owner}/{repo}/rulesets/<id>` and confirm it is active with no bypass actors and has the `pull_request` rule and the `required_status_checks` rule with `🎭 Functional Tests (E2E)`, `🛡️ Required Status Check` and `strict_required_status_checks_policy: true` (spec requirement "Main receives only up-to-date, tested pull requests"; design Context); verify by recording the date and the values found in design.md Context, and stop and raise it with the user if any of them differs

## 2. Workflow and its documentation

- [x] 2.1 Change the `functional-tests` job condition in `.github/workflows/ci-cd.yml` to run only for `pull_request` events, leaving the `pull_request` trigger's activity types at their default (design D1); verify the workflow file still parses as YAML and, if `actionlint` is available, that it reports no error for the job
- [x] 2.2 Rewrite the `required-status-check` script to decide by event (design D2): for `pull_request` require build, unit tests and functional tests to be `success`; for `push` require build and unit tests to be `success` and accept functional tests that are `skipped` or `success`, failing on `failure` or `cancelled`; update its log messages to match; verify by running the script locally with the `${{ }}` values substituted for these cases and checking the exit codes: pull request all success (0), pull request functional tests failed (1), push to `main` with functional tests skipped (0), push to `main` with unit tests failed (1), push to a feature branch with functional tests skipped (0)
- [x] 2.3 Update the CI/CD Pipeline and Deployment sections of `README.md` (design D4): browser tests gate the pull request; a merge to `main` builds, runs the unit test jobs and deploys without running them again, because the `main-merge` ruleset only merges pull requests that are up to date and whose browser tests passed; remove "Gate 2" with its E2E re-execution and the "Full double-validation" trigger line; verify `grep -n "Re-execution of full workflow tests\|double-validation" README.md` finds nothing and the new text names the ruleset

## 3. Check the pipeline on GitHub

- [x] 3.1 Open the pull request for this change and verify in its pull request run that `Functional Tests (E2E)` runs and `Required Status Check` passes, and in the push run of the same branch that `Functional Tests (E2E)` is skipped (spec requirements "Functional tests run for pull requests into main", "Functional tests do not run outside pull requests", "Required status check on a pull request")
  - Done: PR #38 run 48976017341 (pull request) ran `Functional Tests (E2E)` and `Required Status Check` passed; push run 48976006879 of the same branch skipped `Functional Tests (E2E)`.
- [x] 3.2 Push one more commit to the pull request branch and verify that the pull request run for the new commit runs `Functional Tests (E2E)` again (spec scenario "New commit on an open pull request")
  - Done with PR #39, whose branch already had this workflow: its pull request runs for commits c4c873e (48997077913) and 55aefcd (48998379203) each ran `Functional Tests (E2E)` again.
- [x] 3.3 Start a manual run on the pull request branch without `deploy_mcp` and verify that it builds and runs the unit test jobs, skips `Functional Tests (E2E)` and deploys nothing (spec scenario "Manual run")
  - Done: manual run 49089545847 on this branch without `deploy_mcp`: build and unit tests succeeded, `Functional Tests (E2E)` was skipped and both deploy jobs were skipped.
- [x] 3.4 After the merge, verify in the run for the push to `main` that `Functional Tests (E2E)` is skipped, `Required Status Check` passes, the website deploy runs and succeeds, and `Deploy MCP server to Azure` follows its change detection (spec requirements "Required status check on a push" and "Production deployment does not repeat the functional tests")
  - First check after the merge of PR #38: functional tests skipped and status check passed as intended, but the website deploy was skipped. Its condition had no status function, so the implicit `success()` saw the skipped functional tests. The fix is in change `update-about-technicalities-page` (its design D6). Check this task in that change's first push run on `main`.
  - Done in run 49089175432 for the push of PR #40 to `main`: `Functional Tests (E2E)` skipped, `Required Status Check` passed, `Deploy to Azure (main)` succeeded, and `Deploy MCP server to Azure (main)` ran and succeeded because the change detection saw the workflow change.

## Workflow follow-up

- Archive the change once task 3.4 is done: sync the new `ci-cd-pipeline` spec into `openspec/specs/` and move the change to the archive.
- As the last step of the archive, run the wiki ingest in its "After archive" mode; `architecture/ci-cd-and-startup` and the About Technicalities verdicts in `features/information-pages` are expected to change.
