# Design

## Context

See proposal.md (Why) for the motivation and specs/pull-request-review/spec.md for the requirements.

Current state, read on 2026-12-14:

- Repository ruleset `Copilot review for default branch` (active, no bypass actors). It targets the default
  branch (`~DEFAULT_BRANCH`, which is `main`) and holds one rule, `copilot_code_review`, with
  `review_on_push: false` and `review_draft_pull_requests: true`. The repository owner created it in the
  GitHub settings shortly before this change was proposed. No pull request has been reviewed under it yet.
- Ruleset `main-merge` (active, no bypass): pull request required with 0 approvals, required status checks
  `🎭 Functional Tests (E2E)` and `🛡️ Required Status Check` (strict, up to date), no force pushes, no deletion,
  no conversation-resolution requirement. This change leaves it as it is.
- Confirmed again on 2026-12-14 at 20:22 (task 1.1) with `gh api`. Both rulesets are active with no bypass
  actors. `Copilot review for default branch`: `~DEFAULT_BRANCH`, `copilot_code_review` with
  `review_on_push: false` and `review_draft_pull_requests: true`. `main-merge`:
  `required_approving_review_count: 0` and `required_review_thread_resolution: false`.
- The classic branch protection of `main` requires the same two checks, a pull request with 0 approvals and no
  conversation resolution (`required_conversation_resolution: false`). It does not let Copilot comments block
  a merge either.
- CodeRabbit (read on 2026-12-14 from PR #42 and with `gh api`): its GitHub App is installed on the
  repository. On PR #42 it posted a comment saying the repository does not receive automatic reviews because it
  has fewer than 10 stars, and a `CodeRabbit` check in the "skipping" state. No tracked file mentions it, and
  there is no `.coderabbit.yaml`. The repository has no webhook. Neither `main-merge` nor the branch protection
  requires its check: both list only the two GitHub Actions checks.
- `.github/instructions/C# blazor web instructions.instructions.md` (about 10.8k characters) starts with
  `applyTo: '**'` followed by `---`. The opening `---` is missing, so the header is not valid frontmatter. Its
  content predates the database, authentication, the MCP server and the test projects. Examples: "When EF Core
  introduced", "When authentication added", conventional commit messages, "Add bUnit test project".
- There is no `.github/copilot-instructions.md`.
- What Copilot code review reads, according to the GitHub documentation: `.github/copilot-instructions.md`
  (repository-wide) and `.github/instructions/**/*.instructions.md` (path-specific, `applyTo` glob, optional
  `excludeAgent: "code-review"` or `"cloud-agent"`). It reads them from the pull request's head branch, not the
  base branch. Custom instructions are on for code review by default. Since June 2026 there is no character
  limit.
- The rules the instructions should state already exist in the repository:
  - Architecture tests (`Fiszki.ArchitectureTests/LayerTests.cs`, `ConventionTests.cs`).
  - Test projects: `Fiszki.Tests` (xUnit, FluentAssertions, AutoFixture, Moq, EF Core InMemory),
    `Fiszki.McpServer.Tests`, and `Fiszki.FunctionalTests` (SpecFlow `.feature` files with Playwright).
  - The flashcard ownership rule (`wiki/business-rules/flashcard-ownership.md`).
  - OpenSpec (`openspec/`) and the agent-maintained wiki (`wiki/SCHEMA.md`).

## Goals / Non-Goals

**Goals:**
- Copilot reviews against the project's real, current rules, so its comments are about real bugs and rule
  breaks and are not based on outdated guidance.
- Everything the review depends on is versioned in the repository or recorded in the spec and the README. The
  only exception is the ruleset itself, which is a repository setting.

**Non-Goals:**
- Rewriting or deleting the old Blazor instructions file.
- Path-specific review instructions (one repository-wide file is enough at this size).
- Copilot review settings beyond the ruleset, such as review effort, severity filter or dependency scans.
  They keep their defaults.

## Decisions

### D1. The ruleset triggers the review, not a pipeline job
The existing `copilot_code_review` rule is GitHub's own mechanism. It applies to every author's pull requests,
needs no secret and can be read back through the API (`gh api repos/{owner}/{repo}/rulesets`).
- *Alternative: a GitHub Actions job that adds Copilot as a reviewer.* Rejected. The workflow's own token does
  not belong to a Copilot user, so the job would need a personal access token stored as a secret. It would
  also add a job to `ci-cd.yml` that does nothing the ruleset does not already do.
- *Alternative: the owner's personal "automatic review" setting.* Rejected. It covers only pull requests the
  owner opens, and nothing about it is visible in the repository.

### D2. One review per pull request, drafts included
This keeps the current ruleset values (`review_on_push: false`, `review_draft_pull_requests: true`), as the
owner decided. One review per pull request keeps AI credit use and comment noise low. Reviewing drafts gives
feedback early. To get a new review after fixes, request it by hand: Reviewers → Copilot → re-request.

### D3. Advisory only: `main-merge` does not change
Copilot reviews are always "Comment" reviews. They never approve and never request changes, so they cannot
count as a required approval. The only way to make them block a merge would be "Require conversation
resolution before merging", and the owner chose not to turn it on. A failed review (quota exhausted, Copilot
outage) therefore never stops a merge.

### D4. New `.github/copilot-instructions.md`, written for review
This is a repository-wide file, so every review reads it with no `applyTo` needed. The file does not support
`excludeAgent`, so Copilot's other features (cloud agent, chat) read it too. That is acceptable because it
describes the project as it is. Outline:
1. **Project in brief:** two hosts (Blazor Server website with its OAuth authorization server, and the MCP
   server) sharing `Fiszki.Services` (business logic, FluentValidation) and `Fiszki.Database` (EF Core).
   Service-level facts only.
2. **What to look for, in order:** correctness bugs, security (flashcard ownership: every operation is scoped
   to the acting user, and only an administrator may read, never change, another user's flashcards through
   the MCP tool; authorization and OAuth scopes; input validation; no secrets or personal data in logs), then
   missing tests, then broken project rules.
3. **Layer rules** stated as the architecture tests enforce them:
   - The hosts do not depend on each other.
   - Components and MCP tools do not touch the database.
   - The hosts use services only through their interfaces.
   - Services do not depend on ASP.NET Core and do not expose database types.
   - Namespaces have no cycles.
   - Naming and folder conventions (`Interfaces`, `Validation/*Validator`, `Configurations`, `*Exception`,
     `I*`).
4. **Tests a change needs:** service logic → `Fiszki.Tests`; MCP tools → `Fiszki.McpServer.Tests`; a
   user-visible flow → a `.feature` scenario in `Fiszki.FunctionalTests`; a new layer rule → an architecture
   test.
5. **OpenSpec and wiki:** behavior changes come with an OpenSpec change under `openspec/changes/<name>/`, and
   the code should match its specs and tasks. Pages under `wiki/` are maintained by the wiki skills, so do not
   suggest hand edits there.
6. **Public repository:** flag secrets, connection strings, publish profiles, hosting plans, infrastructure
   settings and security thresholds (such as rate-limit values) added to code, comments, the README, the wiki
   or in-app pages.
7. **Review style:** comment in English. Skip style points the compiler and analyzers already enforce. Do not
   review generated files (`bin/`, `obj/`, `*.feature.cs`).

Every claim in the file must be checked against the code or the wiki before it is written.
- *Alternative: `.github/instructions/code-review.instructions.md` with `applyTo: "**"` and
  `excludeAgent: "cloud-agent"`.* Rejected. The owner chose the repository-wide file, and the content is not
  review-only knowledge that other agents should not see.

### D5. The old file gets a valid header and is excluded from review
Add the missing opening `---` and `excludeAgent: "code-review"`. Do not touch the body. Keeping the file
leaves it available to whoever uses it in an IDE. The exclusion meets the requirement "Outdated instructions
do not guide the review" (see the Risks section for the side effect of the fix).
The value is the string `"code-review"`, the only form the GitHub documentation shows. The Copilot extension
in VS Code marks the line as an error ("The 'excludeAgent' attribute must be an array"). We accept that error,
because GitHub's code review is the reader that has to respect the exclusion, and nothing documents that it
accepts an array.
- *Alternative: leave the header broken.* Rejected. Whether Copilot ignores an invalid header is not
  documented, so the review might still read the outdated rules. An explicit exclusion is certain.
- *Alternative: delete the file.* Rejected. That is broader than this change, and the owner chose to keep it.

### D6. README
Add a short "Automatic code review (GitHub Copilot)" subsection to the CI/CD section. It says who reviews, when,
that the review is advisory, where the instructions live, and that it relies on the ruleset
`Copilot review for default branch`. No billing figures and no settings beyond the facts above.

### D7. CodeRabbit is removed by uninstalling its GitHub App
The owner asked for CodeRabbit to be removed. It does not review this repository: it skips reviews of
repositories with fewer than 10 stars. Yet it still adds a comment and a check to every pull request, next to
the Copilot review. Nothing in the repository or the pipeline refers to it (see Context), so nothing there
changes. The app is uninstalled in the GitHub settings (Settings → Applications → Installed GitHub Apps →
CodeRabbit → Configure). There the owner either removes this repository from the app's repository access or
uninstalls the app for the whole account. The second option also affects the account's other repositories. The
CLI token used here cannot manage app installations, so the owner does this step.
- *Alternative: keep the app and turn it off with a `.coderabbit.yaml`.* Rejected. The owner wants it gone,
  and a config file would still leave the app with access to the repository.

## Risks / Trade-offs

- [The ruleset is turned off or changed in the settings, and the requirement silently stops holding] → The
  README and this design name the ruleset. To check it, run `gh api repos/bfijalk/Fiszki/rulesets` and expect
  `Copilot review for default branch` to be active with `copilot_code_review` (`review_on_push: false`,
  `review_draft_pull_requests: true`).
- [Fixing the old file's header makes it valid for Copilot features other than code review, such as the cloud
  agent and IDE chat, with outdated content] → This affects only someone who uses those Copilot features in this
  repository. Updating that file is left for a follow-up, and the task list says so.
- [The review instructions drift as the project changes] → The instructions point to the architecture tests
  and the wiki as the authorities. A change that adds a layer rule or a test project should update the
  instructions in the same pull request.
- [Noisy or wrong comments] → The review is advisory, and the instructions tell Copilot to skip style points
  and to prioritise bugs and security.
- [Pull requests from forks (the repository is public) also get reviewed, each using AI credits] → Pull request
  volume is low. If it becomes a problem, the ruleset can be narrowed later.
- [Copilot reads the instructions from the head branch, so a pull request can change the instructions its own
  review uses] → The review is advisory, and a human still reads the diff of `.github/copilot-instructions.md`.

## Migration Plan

1. Merge the pull request. No deployment is involved, because no application code or workflow changes.
2. Check: Copilot posts a review on that pull request, and its comments reflect the new instructions.
3. Rollback: revert the commit. To stop the reviews altogether, disable the ruleset
   `Copilot review for default branch` in the repository settings. CodeRabbit comes back by installing its
   GitHub App again.
