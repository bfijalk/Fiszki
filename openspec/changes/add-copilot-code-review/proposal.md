# Proposal

## Why

Pull requests into `main` get no code review. The pipeline builds them and runs the tests, but nothing reads
the diff for bugs, security problems or broken project rules. GitHub Copilot can review a pull request on its
own. On 2026-12-14 the repository owner turned this on with the ruleset `Copilot review for default branch`.
The repository does not yet give Copilot its own rules, though. The only Copilot instructions file,
`.github/instructions/C# blazor web instructions.instructions.md`, has a broken header, so it is not applied.
Its content is also out of date: it still says "when EF Core is introduced" and "when authentication is added",
and it asks for conventional commit messages, which this project does not use. If someone fixed the header,
Copilot would make review comments based on those outdated rules.

## What Changes

- Every pull request into `main` gets an automatic GitHub Copilot code review, drafts included, once per pull
  request. A new review of later commits is requested by hand. The trigger is the repository ruleset
  `Copilot review for default branch`, which already exists and stays as it is.
- The review is advisory. Copilot only comments: it does not approve or request changes. The merge rules do not
  change: the `main-merge` ruleset, the required status checks and the deploy conditions stay as they are, and
  unresolved Copilot comments do not block a merge.
- New file `.github/copilot-instructions.md`: short, review-focused instructions that describe the project as it
  is now. They cover its layers and the rules the architecture tests enforce, the test expectations, the
  OpenSpec and wiki conventions, and keeping infrastructure details and secrets out of this public repository.
  Copilot reads them on every review.
- The existing `.github/instructions/C# blazor web instructions.instructions.md` gets a valid header (the
  missing opening `---`) and `excludeAgent: "code-review"`, so its outdated content no longer shapes reviews.
  Its content does not change.
- `README.md` describes the Copilot review in its CI/CD section.
- CodeRabbit is removed, at the owner's request. Its GitHub App was installed on the repository. On every pull
  request it posted a comment and a `CodeRabbit` check, but it skipped the review itself. Copilot becomes the
  only automatic reviewer. The owner uninstalls the app in the GitHub account settings. No repository file,
  workflow, webhook or required check refers to CodeRabbit, so the repository and the pipeline need no change
  for this.
- Not included: re-reviewing every push, making Copilot comments block the merge, a GitHub Actions job that
  requests the review, and rewriting the old instructions file.

## Capabilities

### New Capabilities
- `pull-request-review`: automatic reviews of pull requests into `main`. It covers who reviews, when, what
  guides the review, and how a review affects merging.

### Modified Capabilities
_None._ `ci-cd-pipeline` keeps all its requirements. The Copilot review is not a pipeline job or a status
check, and the merge rules that requirement "Main receives only up-to-date, tested pull requests" describes do
not change.

## Impact

- New: `.github/copilot-instructions.md`.
- Changed: `.github/instructions/C# blazor web instructions.instructions.md` (header only) and `README.md`
  (CI/CD section).
- No application code, no tests and no change to `.github/workflows/ci-cd.yml`.
- Repository settings: none change. The change relies on the existing ruleset
  `Copilot review for default branch` and states that reliance as a requirement.
- GitHub account settings: the CodeRabbit GitHub App is uninstalled, or this repository is removed from its
  installation. Only the owner can do this, in the GitHub settings.
- Each review uses Copilot AI credits. Only one review per pull request keeps that use low.
- Copilot reads its instructions from the pull request's head branch. The pull request that delivers this
  change is therefore the first one reviewed with the new instructions.
- Wiki: `architecture/ci-cd-and-startup` is refreshed by the wiki ingest when the change is archived.
