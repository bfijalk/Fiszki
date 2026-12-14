# Tasks

## 1. Confirm the repository rules the review relies on

- [x] 1.1 Read the rulesets with `gh api repos/{owner}/{repo}/rulesets` and `gh api repos/{owner}/{repo}/rulesets/<id>`. Confirm that `Copilot review for default branch` is active, targets `~DEFAULT_BRANCH`, and has the `copilot_code_review` rule with `review_on_push: false` and `review_draft_pull_requests: true` (spec requirements "Automatic Copilot review of pull requests into main" and "One automatic review per pull request"; design D1, D2). Confirm that `main-merge` has no conversation-resolution requirement (`required_review_thread_resolution: false`) and still has 0 required approvals (spec requirement "The Copilot review does not block merging"; design D3). Verify by recording the date and the values found in design.md Context. If any value differs, stop and raise it with the user.

## 2. Review instructions

- [x] 2.1 Write `.github/copilot-instructions.md` following the outline in design D4. Check every rule against its source before writing it: the layer and convention rules against `Fiszki.ArchitectureTests/LayerTests.cs` and `ConventionTests.cs`, the test stack against the three test `.csproj` files, flashcard ownership against `wiki/business-rules/flashcard-ownership.md`, and the wiki rule against `wiki/SCHEMA.md` (spec requirement "Review instructions in the repository"). Verify that every architecture test in `LayerTests.cs` and `ConventionTests.cs` has a matching rule in the file, and that the file names no type, path or package that does not exist (`grep` each one).
- [x] 2.2 Check `.github/copilot-instructions.md` against the publication rule (spec requirement "Review instructions are safe to publish"): it names services and what they do, never a hosting plan, an Azure setting, a secret name, a publish profile or a rate-limit value. It also tells the reviewer to flag such details in code, comments, the README, the wiki and in-app pages. Verify with `grep -n -i -E "plan|tier|region|sku|publish ?profile|secret|[0-9]+ ?(attempts|requests|minutes)" .github/copilot-instructions.md`: every match must be part of the instruction to flag such details, never a value.
- [x] 2.3 In `.github/instructions/C# blazor web instructions.instructions.md`, add the missing opening `---` and the line `excludeAgent: "code-review"` to the header, and leave the body unchanged (spec requirement "Outdated instructions do not guide the review"; design D5). Verify that `head -4` of the file shows `---`, `applyTo: '**'`, `excludeAgent: "code-review"`, `---`, and that `git diff --stat` shows only the header lines changed (two lines added).

## 3. README

- [x] 3.1 Add the "Automatic code review (GitHub Copilot)" subsection to the CI/CD Pipeline section of `README.md` (design D6). It should say: every pull request into `main`, drafts included, gets one Copilot review; a new review after fixes is requested by hand; the review is advisory and does not block the merge; it follows `.github/copilot-instructions.md`; it relies on the ruleset `Copilot review for default branch`. Verify that `grep -n "Copilot" README.md` shows the subsection, that the subsection names the ruleset and the instructions file, and that it contains no billing figure or setting beyond those facts.

## 4. Check the review on GitHub

- [ ] 4.1 Open the pull request for this change into `main` and verify that Copilot posts a review on it without anyone requesting it (spec scenario "Pull request opened"). Record the pull request number and the time of the review here.
  - Not yet. PR #42 was opened at 19:27 UTC and its checks passed (`mergeStateStatus: CLEAN`), but 20 minutes later there was no Copilot review and no review request on its timeline. A request by hand (`gh pr edit 42 --add-reviewer @copilot`, and `POST .../pulls/42/requested_reviewers` with `copilot-pull-request-reviewer[bot]`) was accepted but ignored: Copilot did not appear among the requested reviewers. Copilot code review is therefore not available to the author's account. The ruleset is configured correctly (task 1.1).
  - Spec scenario "No Copilot review" seen meanwhile: without any Copilot review, PR #42 met every merge rule and was mergeable (`CLEAN`).
- [ ] 4.2 Push one more commit to that pull request and verify that Copilot does not review it again on its own. Then request a review by hand (Reviewers → Copilot) and verify that Copilot reviews the current code (spec scenarios "New commit on a reviewed pull request" and "Review requested by hand").
- [ ] 4.3 Verify that the pull request can be merged while Copilot comments are still unresolved, once `🎭 Functional Tests (E2E)` and `🛡️ Required Status Check` have passed: the merge button is enabled and the merge box names no review or conversation requirement (spec scenario "Unresolved Copilot comments"). Record the result here.

## 5. Remove CodeRabbit

- [x] 5.1 Confirm that nothing in the repository or the pipeline refers to CodeRabbit (design D7, Context). `git grep -i coderabbit` finds nothing, there is no `.coderabbit.yaml`, `gh api repos/{owner}/{repo}/hooks` lists no webhook, and the required checks of `main-merge` and of the `main` branch protection are only `🎭 Functional Tests (E2E)` and `🛡️ Required Status Check`. Verify by recording the result here.
  - Done on 2026-12-14: all four hold, so the repository and `ci-cd.yml` need no change.
- [ ] 5.2 The owner uninstalls the CodeRabbit GitHub App, or removes this repository from its installation, under Settings → Applications → Installed GitHub Apps → CodeRabbit → Configure (design D7). Verify that the next commit pushed to the pull request of this change gets no `CodeRabbit` check and no new CodeRabbit comment.

## Workflow follow-up

- Follow-up outside this change: bring `.github/instructions/C# blazor web instructions.instructions.md` up to date or delete it. Its outdated content can now reach Copilot features other than code review (design, Risks).
- Archive the change once group 4 is done. Sync the new `pull-request-review` spec into `openspec/specs/` and move the change to the archive.
- As the last step of the archive, run the wiki ingest in its "After archive" mode. `architecture/ci-cd-and-startup` is expected to change (automatic review of pull requests, the rulesets the process relies on).
