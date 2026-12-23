# ci-cd-pipeline Specification

## Purpose

Defines when the CI/CD pipeline runs its test jobs, what its required status check accepts for each kind
of run, and what a production deployment waits for, so that every change is browser-tested once, before it
reaches `main`.

## Requirements

### Requirement: Build and unit tests run on every pipeline run
The pipeline SHALL build the solution and run the unit test jobs (the unit, MCP server, architecture and
database integration test projects) for every push to any branch, every pull request into `main` and every
manual run. The database integration tests SHALL run against the database engine the deployed applications
use, in a container that the tests start themselves.

#### Scenario: Push to main after a merge
- **WHEN** a merged pull request creates a push to `main`
- **THEN** the pipeline builds the solution and runs the unit test jobs

#### Scenario: Pull request
- **WHEN** a pull request into `main` is opened or gets a new commit
- **THEN** the pipeline builds the solution and runs the unit test jobs

#### Scenario: Database integration test fails
- **WHEN** a database integration test fails on a push or a pull request
- **THEN** the unit test jobs fail, so the required status check fails and nothing is deployed

### Requirement: Functional tests run for pull requests into main
The pipeline SHALL run the functional (browser) tests for a pull request into `main` when it is opened,
when it gets new commits and when it is reopened, against the code of its latest commit.

#### Scenario: Pull request opened
- **WHEN** a pull request into `main` is opened
- **THEN** the pipeline runs the functional tests

#### Scenario: New commit on an open pull request
- **WHEN** a new commit is pushed to the branch of an open pull request into `main`
- **THEN** the pipeline runs the functional tests again for that commit

### Requirement: Functional tests do not run outside pull requests
The pipeline SHALL NOT run the functional tests for a push to any branch, `main` included, or for a manual
run.

#### Scenario: Push to main after a merge
- **WHEN** a merged pull request creates a push to `main`
- **THEN** the pipeline does not run the functional tests

#### Scenario: Push to a feature branch
- **WHEN** a commit is pushed to a branch other than `main`
- **THEN** the pipeline does not run the functional tests for that push

#### Scenario: Manual run
- **WHEN** the pipeline is started by hand
- **THEN** the pipeline does not run the functional tests

### Requirement: Required status check on a pull request
For a pull request, the required status check SHALL pass only when the build, the unit test jobs and the
functional tests all succeeded.

#### Scenario: Everything passed
- **WHEN** the build, the unit test jobs and the functional tests of a pull request all succeed
- **THEN** the required status check passes

#### Scenario: Functional tests failed
- **WHEN** the functional tests of a pull request fail or are cancelled
- **THEN** the required status check fails

### Requirement: Required status check on a push
For a push to any branch, `main` included, the required status check SHALL pass when the build and the
unit test jobs succeeded and the functional tests were skipped.

#### Scenario: Push to main after a merge
- **WHEN** the build and the unit test jobs of a push to `main` succeed and the functional tests are skipped
- **THEN** the required status check passes

#### Scenario: Unit tests failed on main
- **WHEN** the unit test jobs of a push to `main` fail
- **THEN** the required status check fails

### Requirement: Production deployment does not repeat the functional tests
After a push to `main`, the pipeline SHALL deploy the website once the build, the unit test jobs and the
required status check succeeded, without running the functional tests again. The MCP server deployment
SHALL keep its own conditions and follow the same checks.

#### Scenario: Merge deploys after build and unit tests
- **WHEN** a merged pull request creates a push to `main` and its build, unit test jobs and required status check succeed
- **THEN** the website is deployed to production without a new functional test run

#### Scenario: No deployment when unit tests fail
- **WHEN** the unit test jobs of a push to `main` fail
- **THEN** neither the website nor the MCP server is deployed

#### Scenario: MCP server deployment unchanged
- **WHEN** a push to `main` changes inputs of the MCP server and its build, unit test jobs and required status check succeed
- **THEN** the MCP server is deployed, without a functional test run

### Requirement: Main receives only up-to-date, tested pull requests
The repository SHALL accept changes to `main` only by merging a pull request that is up to date with `main`
and whose functional tests and required status check passed on its latest commit, so the code deployed from
`main` is the code those tests ran on. Nobody SHALL be able to bypass this rule.

#### Scenario: Pull request behind main
- **WHEN** a pull request whose checks passed is behind `main` because another pull request was merged
- **THEN** it cannot be merged until it is updated and its functional tests pass on the updated commit

#### Scenario: Functional tests failed
- **WHEN** the functional tests of a pull request's latest commit failed
- **THEN** the pull request cannot be merged

#### Scenario: Direct push to main
- **WHEN** anyone, an administrator included, pushes a commit directly to `main`
- **THEN** the push is refused
