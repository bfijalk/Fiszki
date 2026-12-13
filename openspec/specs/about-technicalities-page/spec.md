# about-technicalities-page Specification

## Purpose

Defines the public About Technicalities page: what a technical reader learns about Fiszki from it, that every
statement on it holds for the application as it runs, and that it gives away no operational details.

## Requirements

### Requirement: Page open to every visitor
The system SHALL serve the About Technicalities page at `/about-technicalities`, with the browser title
"About Technicalities - Fiszki", to every visitor whether or not they are logged in. The page SHALL show fixed
content and SHALL NOT read or show any user's data.

#### Scenario: Visitor who is not logged in
- **WHEN** a visitor who is not logged in opens `/about-technicalities`
- **THEN** the page is shown, without a redirect to the login page

#### Scenario: Logged-in user
- **WHEN** a logged-in user opens `/about-technicalities`
- **THEN** the same content is shown, with nothing specific to that user

### Requirement: Sections of the overview
The page SHALL present these sections in this order: Project Overview, Technology Stack, System
Architecture, CI/CD Pipeline, Azure Cloud Deployment, Development Practices and Quality Assurance.

#### Scenario: Section order
- **WHEN** a visitor reads the page from top to bottom
- **THEN** the sections appear in the order Project Overview, Technology Stack, System Architecture, CI/CD Pipeline, Azure Cloud Deployment, Development Practices, Quality Assurance

### Requirement: Features the application has
The Project Overview SHALL list the features available to users:
- AI flashcard generation;
- manual flashcard creation;
- the flashcard list with flipping between question and answer;
- marking flashcards as learned, with a learning progress percentage;
- the leaderboard with points;
- account sign-in;
- reading Fiszki data from AI assistants through the MCP server.

#### Scenario: Recent features listed
- **WHEN** a visitor reads the Project Overview
- **THEN** it lists marking flashcards as learned with the learning progress percentage, the leaderboard with points, and access from AI assistants

#### Scenario: No study sessions claimed
- **WHEN** a visitor reads the Project Overview
- **THEN** it does not claim interactive learning sessions or spaced repetition scheduling

### Requirement: Both applications in the architecture
The System Architecture section SHALL show the website and the MCP server as two applications that share
the service and data layers. It SHALL show the OAuth authorization server as part of the website, and SHALL
state that automated architecture tests check the layer rules.

#### Scenario: Two hosts
- **WHEN** a visitor reads the System Architecture section
- **THEN** it describes the website and the MCP server as separate applications using the same services and database

#### Scenario: OAuth and MCP relationship
- **WHEN** a visitor reads the System Architecture section
- **THEN** it says that AI assistants sign the user in through the website's OAuth server and then call the MCP server's read-only tools with the token they receive

#### Scenario: Enforced layers
- **WHEN** a visitor reads the System Architecture section
- **THEN** it says that the layer rules are verified by architecture tests that run in the pipeline

### Requirement: Pipeline description matches the workflow
The CI/CD Pipeline section SHALL describe when each stage runs:
- build and the unit, MCP server and architecture tests on every run;
- browser tests on pull requests into `main`;
- the website deployment after a push to `main`;
- the MCP server deployment only when its inputs changed or on a manual request.

#### Scenario: When the browser tests run
- **WHEN** a visitor reads the CI/CD Pipeline section
- **THEN** it says that the browser tests run for pull requests into `main` and not again after the merge

#### Scenario: What a deployment does
- **WHEN** a visitor reads the deployment stage
- **THEN** it lists only steps the workflow performs, and claims no database migration, health check validation, automated rollback or zero-downtime step

### Requirement: Only claims the application backs
The page SHALL NOT state a feature, framework version, design pattern, tool or practice that the code, the
pipeline or the hosting does not have.

#### Scenario: Framework version
- **WHEN** the page names the .NET or ASP.NET Core version
- **THEN** it is the version that every project targets

#### Scenario: Patterns and AI handling
- **WHEN** a visitor reads the stack and architecture sections
- **THEN** they claim no repository pattern, no retry logic for AI calls and no token cost optimization

#### Scenario: Quality assurance
- **WHEN** a visitor reads the Quality Assurance and Development Practices sections
- **THEN** they claim no security scanning and no coverage quality gate

### Requirement: No operational details
The page SHALL name the hosting services and what each one is for. It SHALL NOT disclose:
- hosting plans or tiers;
- how resources are configured (operating system, region, size, scaling, network, domain or deployment slots);
- application settings or secret names;
- security limits such as rate-limit values.

#### Scenario: Hosting section
- **WHEN** a visitor reads the Azure Cloud Deployment section
- **THEN** it names the services that host the website, the MCP server, the database and the monitoring, with their role, and no plan, size, region, operating system, network or scaling detail

#### Scenario: Security features without their limits
- **WHEN** the page mentions that authorization requests are rate limited
- **THEN** it does not state the limit or the time window
