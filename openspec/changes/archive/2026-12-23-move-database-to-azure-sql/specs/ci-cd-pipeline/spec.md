## MODIFIED Requirements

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
