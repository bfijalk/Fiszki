# Spec Delta

## Purpose

Defines how pull requests into `main` are reviewed automatically: who reviews them and when, what guides the
review, and what effect the review has on merging.

## ADDED Requirements

### Requirement: Automatic Copilot review of pull requests into main
Every pull request into `main` SHALL get a GitHub Copilot code review without anyone requesting it. This
SHALL include draft pull requests.

#### Scenario: Pull request opened
- **WHEN** a pull request into `main` is opened
- **THEN** Copilot reviews it and posts its review comments on the pull request, with nobody asking for the review

#### Scenario: Draft pull request opened
- **WHEN** a draft pull request into `main` is opened
- **THEN** Copilot reviews it while it is still a draft

### Requirement: One automatic review per pull request
Copilot SHALL review a pull request automatically once. New commits SHALL NOT start another automatic review.
A person SHALL be able to request another Copilot review of the pull request at any time.

#### Scenario: New commit on a reviewed pull request
- **WHEN** a new commit is pushed to a pull request into `main` that Copilot has already reviewed
- **THEN** Copilot does not review it again on its own

#### Scenario: Review requested by hand
- **WHEN** a person requests a Copilot review on an open pull request into `main`
- **THEN** Copilot reviews the pull request's current code

### Requirement: The Copilot review does not block merging
The Copilot review SHALL be advisory. Its comments, resolved or not, and a missing or failed review SHALL NOT
block a merge into `main`. Only the merge rules of the `ci-cd-pipeline` capability decide whether a pull
request can be merged.

#### Scenario: Unresolved Copilot comments
- **WHEN** a pull request into `main` has unresolved Copilot comments and meets every merge rule of `ci-cd-pipeline`
- **THEN** it can be merged

#### Scenario: No Copilot review
- **WHEN** Copilot did not review a pull request, for example because its review failed, and the pull request meets every merge rule of `ci-cd-pipeline`
- **THEN** it can be merged

### Requirement: Review instructions in the repository
Review instructions kept in the repository SHALL guide the Copilot review. They SHALL describe the project as
it is: its layers and the rules the architecture tests enforce, what tests a change needs, and how OpenSpec
changes and the wiki are kept. Copilot SHALL read them from the pull request's head branch.

#### Scenario: Review of a pull request
- **WHEN** Copilot reviews a pull request into `main`
- **THEN** it follows the review instructions as they are on that pull request's head branch

#### Scenario: Pull request that changes the review instructions
- **WHEN** a pull request changes the review instructions
- **THEN** Copilot reviews that pull request with the changed instructions

### Requirement: Outdated instructions do not guide the review
An instruction file in the repository that does not describe the project as it is SHALL NOT guide the Copilot
review, even when other Copilot features still use it.

#### Scenario: Out-of-date Blazor instructions
- **WHEN** Copilot reviews a pull request into `main`
- **THEN** it does not use the Blazor coding instructions that predate the database, authentication and test projects

### Requirement: Review instructions are safe to publish
The repository is public, so the review instructions SHALL NOT contain secrets, hosting plans, infrastructure
configuration or security thresholds such as rate-limit values. They SHALL tell the reviewer to flag such
details when a pull request adds them to code, documentation, the wiki or in-app pages.

#### Scenario: Instructions content
- **WHEN** someone reads the review instructions
- **THEN** they find no secret, hosting plan, infrastructure setting or security threshold

#### Scenario: Pull request adds an infrastructure detail
- **WHEN** a pull request adds a hosting plan, an infrastructure setting or a security threshold to the README, the wiki or an in-app page
- **THEN** the review instructions tell Copilot to flag it
