# Fiszki

[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![Status](https://img.shields.io/badge/status-beta-green)](#project-status)
[![License](https://img.shields.io/badge/license-MIT-blue)](#license)

> AI-powered flashcard creation and spaced-repetition learning platform built with Blazor Server, Azure SQL Database, and OpenRouter integration.

A modern web application that revolutionizes flashcard creation by combining AI assistance with proven spaced repetition techniques. Generate high-quality study materials from your content in seconds, then master them through scientifically-backed learning sessions.

---

## Table of Contents

1. [Features](#features)
2. [Tech Stack](#tech-stack)
3. [Getting Started](#getting-started)
4. [Project Structure](#project-structure)
5. [Development](#development)
6. [Testing Strategy](#testing-strategy)
7. [CI/CD Pipeline](#cicd-pipeline)
8. [Deployment](#deployment)
9. [Environment Configuration](#environment-configuration)
10. [MCP Server](#mcp-server)
11. [Architecture](#architecture)
12. [Security & Privacy](#security--privacy)
13. [Contributing](#contributing)
14. [Roadmap](#roadmap)
15. [License](#license)

---

## Features

### 🤖 AI-Powered Generation
- **Smart Content Analysis**: Paste any text (50+ characters) and let AI create relevant flashcards
- **OpenRouter Integration**: Leverages advanced language models for high-quality question/answer pairs
- **Review & Edit**: Accept, modify, or reject AI suggestions before saving
- **Multi-language Support**: Generate flashcards in multiple languages

### 📚 Manual Creation
- **Full Control**: Create custom flashcards with complete control over content
- **Rich Text Support**: Add detailed questions and answers
- **Tagging System**: Organize cards with custom tags for better management
- **Bulk Operations**: Efficient management of large flashcard collections

### 🧠 Spaced Repetition Learning (Planned)
- **Scientific Approach**: Will be based on proven spaced repetition algorithms
- **Progress Tracking**: Planned monitoring of learning progress with detailed statistics
- **Adaptive Scheduling**: Future feature for cards to appear at optimal intervals for retention
- **Interactive Study Sessions**: Basic flip-card interface available, advanced features planned

### 👤 User Management
- **Secure Authentication**: Account creation with password hashing
- **Personal Collections**: Isolated user data with full privacy
- **Data Control**: Complete account and data deletion capabilities
- **Session Management**: Secure login/logout functionality

### 📊 Analytics & Insights (Planned)
- **Learning Statistics**: Planned tracking of generated vs manual cards
- **Study Metrics**: Future monitoring of session frequency and performance
- **Visual Feedback**: Basic indicators for card types and sources available
- **Progress Reports**: Planned feature to understand learning patterns

---

## Tech Stack

### Backend
- **.NET 10**: Latest version with modern C# features
- **Blazor Server**: Server-side rendering with real-time UI updates
- **Entity Framework Core**: ORM with the SQL Server provider
- **Azure SQL Database**: the database of the deployed applications; SQL Server in a container locally and in the database tests
- **BCrypt.Net**: Secure password hashing

### Frontend
- **Blazor Components**: Reusable, maintainable UI components
- **MudBlazor**: Material Design component library
- **Bootstrap**: Responsive CSS framework
- **Custom CSS**: Tailored styling for optimal UX

### AI Integration
- **OpenRouter**: Gateway to multiple LLM providers
- **HTTP Client**: Efficient API communication
- **JSON Processing**: Structured AI response handling

### Testing & Quality
- **xUnit**: Primary testing framework
- **bUnit**: Blazor component testing
- **FluentValidation**: Input validation
- **AutoFixture**: Test data generation
- **FluentAssertions**: Readable test assertions

---

## Getting Started

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- [Docker Desktop](https://www.docker.com/products/docker-desktop/) or Podman, for the local SQL Server. The SQL
  Server image is published for amd64 only: on Apple Silicon, turn on *Settings* → *General* → *Use Rosetta for
  x86_64/amd64 emulation on Apple Silicon* in Docker Desktop.
- The Entity Framework Core tools: `dotnet tool install --global dotnet-ef`
- [Git](https://git-scm.com/)

### Installation

1. **Clone the repository**
```bash
git clone https://github.com/bfijalk/Fiszki.git
cd Fiszki
```

2. **Install dependencies**
```bash
dotnet restore Fiszki.sln
```

3. **Set up the database**
```bash
# Start SQL Server in a container (localhost:1433, data kept in a named volume)
docker compose -f database/compose.yaml up -d

# Create the schema of the fiszki_dev database
dotnet ef database update --project Fiszki.Database/Fiszki.Database.csproj --startup-project Fiszki.csproj
```

   The `appsettings.Development.json` files of the website and the MCP server point to this server, with a
   password used only by this local container. Start the database before the applications: started without it,
   they run and log that the database cannot be reached, and the website stores its pre-registered OAuth test client
   only at its next start. Stop the server with `docker compose -f database/compose.yaml stop`; add `down -v` instead
   to delete its data.

4. **Configure environment variables**
```bash
# Set up user secrets for development
dotnet user-secrets init

# Optional: the application's OpenRouter key, used by every user who has not saved their own key
dotnet user-secrets set "OpenRouter:ApiKey" "your-openrouter-api-key"

# Optional in development: the key that encrypts the OpenRouter keys users save on the Account page
dotnet user-secrets set "OpenRouter:UserKeyEncryptionKey" "$(openssl rand -base64 32)"
```

   - **Without any OpenRouter key** the application still runs: the Generate page explains that AI generation
     is not available and offers manual creation. Each user can save their own OpenRouter key on the
     **Account** page; it takes precedence over the application's key.
   - **`OpenRouter:UserKeyEncryptionKey`** is 32 random bytes encoded in base64 (the `openssl` command above
     prints one). Saved user keys are stored encrypted with it. In Development and in test mode it is
     optional: without it a temporary key is generated at startup, and keys saved during that run can no
     longer be read after a restart (users are asked to enter them again). Anywhere else it is required for
     saving personal keys; without it, or with a value that is not 32 bytes of base64, the application still
     runs, saving personal keys is switched off and the startup log says why.

5. **Run the application**
```bash
dotnet run
```

6. **Open in browser**
Navigate to `https://localhost:5001` (or the URL shown in console)

---

## Project Structure

```
Fiszki/
├── Components/                 # Blazor components
│   ├── Pages/                 # Page components
│   │   ├── Generate/          # AI generation workflow
│   │   ├── Flashcards.razor   # Card management
│   │   ├── Login.razor        # Authentication
│   │   └── ...
│   └── Layout/                # Layout components
├── Fiszki.Database/           # Data layer
│   ├── Entities/              # EF Core entities
│   ├── Configurations/        # Entity configurations
│   ├── Migrations/            # Database migrations
│   └── FiszkiDbContext.cs     # Database context
├── Fiszki.Services/           # Business logic
│   ├── Services/              # Domain services
│   ├── Models/                # DTOs and view models
│   ├── Commands/              # Command pattern
│   └── Validation/            # FluentValidation
├── Fiszki.Tests/              # Unit tests
├── Fiszki.ArchitectureTests/  # Architecture rules (ArchUnitNET)
├── Fiszki.DatabaseTests/      # Tests against SQL Server in a container (Testcontainers)
├── Fiszki.FunctionalTests/    # Integration & E2E tests
├── database/                  # Local SQL Server (compose file)
├── docs/migrations/           # Idempotent SQL script of the migrations
├── monitoring/                # Local Prometheus, Tempo and Grafana (see Local Monitoring)
└── wwwroot/                   # Static assets
```

---

## Development

### Running Tests
```bash
# Run all tests (the database tests need Docker, see below)
dotnet test Fiszki.sln

# Run with coverage
dotnet test Fiszki.sln --collect:"XPlat Code Coverage"

# Run specific test categories
dotnet test Fiszki.sln --filter "Category=Unit"
dotnet test Fiszki.sln --filter "Category=Integration"

# Database tests: start SQL Server in a container themselves (Docker must be running)
dotnet test Fiszki.DatabaseTests
```

**Browser tests and AI generation.** Start the website with `./test-mode.sh` (test mode, in-memory database,
http://localhost:5000), then run `dotnet test Fiszki.FunctionalTests/Fiszki.FunctionalTests.csproj`; set
`FISZKI_BASE_URL` to test an instance on another address. Without `OPENROUTER_API_KEY`, `test-mode.sh` switches
on the fake AI model (`OpenRouter:UseFakeModel`): generation returns fixed cards ("Test card 1", ...) and never
contacts OpenRouter, so the tests run offline and cost nothing. Like the real model, it delivers the cards one at
a time, with a pause of `OpenRouter:FakeModelCardDelay` (150 ms by default) before each, so the progress and
Cancel on the Generate page can be seen and tested. With `OPENROUTER_API_KEY` set, the real model is
used with that key. The fake model is honored only in test mode, and the CI pipeline switches it off so that
pull requests are tested against OpenRouter with the pipeline's key. The integration tests switch it on through
`appsettings.Test.json`.

### Database Migrations
```bash
# Add new migration
dotnet ef migrations add YourMigrationName --project Fiszki.Database/Fiszki.Database.csproj --startup-project Fiszki.csproj

# Update database
dotnet ef database update --project Fiszki.Database/Fiszki.Database.csproj --startup-project Fiszki.csproj
```

The application does not apply migrations when it starts, and the deployment pipeline does not either.
`docs/migrations/` holds one idempotent SQL script of every migration, named after the newest one. It is run by
hand against the production database **before** the version that needs it is deployed. After adding a migration,
generate the script again and remove the previous one:

```bash
dotnet ef migrations script --idempotent --project Fiszki.Database/Fiszki.Database.csproj --startup-project Fiszki.csproj \
  --output docs/migrations/<newest migration>.sql
```

Run the script in a tool that has `QUOTED_IDENTIFIER` on, such as the Azure portal's query editor or SSMS; with
`sqlcmd`, add `-I`. The OAuth tables have filtered indexes, which need it. The database tests check that the
newest script runs twice on an empty database.

### Code Quality
```bash
# Format code
dotnet format

# Analyze code
dotnet analyze
```

### Local Monitoring (metrics, traces and logs)

When the website or the MCP server runs locally, it collects metrics with OpenTelemetry and serves them at
`/metrics` in the Prometheus format, without sign-in. When an OTLP endpoint is configured, it also sends traces,
and when a logs endpoint is configured, its logs. The stack in `monitoring/` collects and shows all three:
**Prometheus** for metrics, **Tempo** for traces, **Loki** for logs and **Grafana** for looking at them. Use it to
see the traffic a browser test run generates and what the applications logged while doing it.

Metrics and traces only happen in local development and test mode: the deployed applications serve no `/metrics`
and send no traces, and CI does not use the stack. Logs are sent wherever a logs endpoint is configured (see
*Logs of the deployed applications* below).

1. **Start the stack** (Docker or Podman):
   ```bash
   docker compose -f monitoring/compose.yaml up -d
   # or
   podman compose -f monitoring/compose.yaml up -d
   ```
2. **Start the applications**
   - For browser test runs: `./test-mode.sh` starts the website in test mode on http://localhost:5000 with
     metrics, traces and logs.
   - For local development: use the `http-telemetry` launch profile, in your IDE or with
     `dotnet run --project Fiszki.csproj --launch-profile http-telemetry` and
     `dotnet run --project Fiszki.McpServer/Fiszki.McpServer.csproj --launch-profile http-telemetry`.
     The default `http` profile serves metrics but sends no traces or logs. Avoid the `https` profile while
     watching metrics: it redirects Prometheus to an HTTPS address it cannot use.
   - Starting the website in test mode by hand instead of with `test-mode.sh`? Run
     `export OTEL_EXPORTER_OTLP_ENDPOINT=http://localhost:4317` and
     `export OTEL_EXPORTER_OTLP_LOGS_ENDPOINT=http://localhost:3100/otlp/v1/logs` first to get its traces and logs.
3. **Run the browser tests**: `dotnet test Fiszki.FunctionalTests/Fiszki.FunctionalTests.csproj`.
4. **Open Grafana** at http://localhost:3000 (no sign-in). Its home page is the **Fiszki** dashboard: choose the
   application at the top (`fiszki-website-test` for browser test runs, `fiszki-website-development`,
   `fiszki-mcp-server`). Click a trace ID under *Recent traces* to see its spans, or search every trace in
   *Explore* → *Tempo*, for example with `{resource.service.name="fiszki-website"}`. New traces appear after about
   half a minute. The *Logs* row at the bottom shows the application's log volume by level and its latest records.
5. **Browse the logs** in *Drilldown* → *Logs*, or in *Explore* → *Loki*, for example with
   `{service_name="fiszki-website"} | event_name="ClientMetadataDocumentRefused"`. Every value of a log message is
   a field you can filter on (`| UserId="..."`), and every Fiszki event has a stable `event_name`. A record written
   while a request or a click was traced has a `trace_id`: expand the record and choose *Open trace*. From a trace,
   *Logs for this span* shows the records written during it.
6. **Prometheus** is at http://localhost:9090; *Status* → *Target health* shows which applications it reaches.
7. **Stop the stack**: `docker compose -f monitoring/compose.yaml down` (add `-v` to delete the stored metrics,
   traces and logs, which are otherwise kept for 7 days).

Good to know:

- In Blazor Server, most of what a test does (clicks, typing, navigation) travels over one SignalR connection,
  not as HTTP requests. Watch the *UI events handled*, *Circuits* and *SignalR* panels; every handled click is
  its own trace (`Event onclick -> ...`).
- Database query spans appear only in local development against the local SQL Server: test mode uses the
  in-memory database. They show the SQL text with parameter placeholders, never the parameter values.
- The applications keep working when the stack is not running; the traces and logs they cannot send are dropped.
- Logs never contain passwords, tokens, codes, keys, flashcard text, source text or AI answers. A user appears
  only by account id and masked email address (`ja***@example.com`).
- All ports are published on `127.0.0.1` only.
- **macOS:** the AirPlay Receiver listens on port 5000. If Prometheus starts collecting before the website in
  test mode is up, it can stay connected to AirPlay and show the target as down (HTTP 403). Turn the AirPlay
  Receiver off (*System Settings* → *General* → *AirDrop & Handoff*), or restart Prometheus after starting test
  mode: `docker compose -f monitoring/compose.yaml restart prometheus`.
- After editing `monitoring/grafana/dashboards/fiszki.json`, restart Grafana to load it:
  `docker compose -f monitoring/compose.yaml restart grafana`.

### Logs of the deployed applications

The deployed website and MCP server send their logs to **Grafana Cloud**, where they can be searched the same way
as in the local Grafana. Nothing else is sent: metrics and traces stay local. Two settings of each deployed
application switch it on, and they are set outside the repository:

- `OTEL_EXPORTER_OTLP_LOGS_ENDPOINT`: the logs address of the destination (OTLP over HTTP, the full `/v1/logs` URL).
- `OTEL_EXPORTER_OTLP_LOGS_HEADERS`: its credentials, as `Authorization=Basic%20<credentials>` (the `%20` is
  decoded to a space).

Without them an application sends no logs, which is the case in CI and in the integration tests. When the
destination cannot be reached, the logs are dropped and the application keeps working.

---

## Testing Strategy

### Unit Tests
- **Services**: Business logic validation
- **Validators**: Input validation rules
- **Utilities**: Helper functions and algorithms
- **Coverage**: 80%+ for core business logic

### Integration Tests
- **Database**: `Fiszki.DatabaseTests` runs the migration, the leaderboard and flashcard queries, email uniqueness,
  dates and the OAuth store against SQL Server in a container that the tests start themselves (Testcontainers),
  from the same image as `database/compose.yaml`, locally and in CI
- **API**: Service layer integration
- **Authentication**: Login/logout workflows

### Architecture Tests
- **Framework**: [ArchUnitNET](https://github.com/TNG/ArchUnitNET) in `Fiszki.ArchitectureTests`, run with `dotnet test Fiszki.ArchitectureTests`
- **Intent**: the rules state the intended architecture, not the current code. A failing rule names code to fix; rules are not narrowed or given exceptions to make them pass
- **Layers**: the website and the MCP server do not depend on each other; Blazor components and MCP tools never reference `Fiszki.Database`; Blazor components change the signed-in user through `IUserSession`, never by casting to the authentication state provider; the hosts neither query data themselves nor use service implementations outside their composition root (`Program`); `Fiszki.Services` stays free of ASP.NET Core and its contracts do not expose database types; namespaces are free of cycles
- **Conventions**: services implement an interface from `Fiszki.Services.Interfaces`, validators live in `Fiszki.Services.Validation`, EF Core configurations in `Fiszki.Database.Configurations`, exceptions end with `Exception` (those of `Fiszki.Services` live in `Fiszki.Services.Exceptions`), interfaces start with `I`
- **Not tested**: the direction between the projects themselves, which the project references already enforce

### Component Tests
- **Blazor Components**: UI behavior and rendering
- **User Interactions**: Form submissions and navigation
- **State Management**: Component state changes

### Functional Tests
- **End-to-End**: Complete user workflows
- **Cross-browser**: Chrome, Firefox, Safari compatibility
- **Performance**: Load testing and optimization

---

## CI/CD Pipeline

### Fully Integrated CI/CD Process

Browser (E2E) tests **gate every pull request**; a merge to `main` then builds, runs the unit tests and deploys, without running the browser tests a second time.

#### Continuous Integration
- **Automated Testing**: Multi-stage testing pipeline with **independent job execution**
- **Build Stage**: .NET compilation and artifact generation
- **Unit Testing Stage**: Fast, isolated service layer validation with xUnit
- **Integration Testing Stage**: Database interactions with EF Core
- **E2E Testing Stage**: Comprehensive browser automation with Playwright
- **Test Environment**: Application runs in **isolated test mode with in-memory database**
- **Browser Automation**: **Real user interaction simulation** across multiple browsers
- **Code Quality**: Static analysis, linting validation, and comprehensive coverage reports
- **Build Verification**: Ensures successful compilation across environments
- **Security Scanning**: Dependency vulnerability checks and security validation

#### When the Tests Run
1. **Pull request into `main`** (opened, new commits, reopened):
   - ✅ **Build Stage**: Compilation and artifact generation
   - ✅ **Unit Testing Stage**: the unit test jobs (independent job)
   - ✅ **E2E Testing Stage (Playwright)**: Full application workflow testing in test mode (independent job)
   - ✅ **Required Status Check**: blocks the merge unless all three passed

2. **Merge to `main`** (the push the merge creates):
   - ✅ **Build Stage**: Release build and the artifacts that are deployed
   - ✅ **Unit Testing Stage**: the unit test jobs
   - ⏭️ **E2E Testing Stage**: not repeated
   - 🚀 **Deployment** once the build, the unit tests and the status check passed

3. **Other pushes and manual runs**: build and unit tests only.

**Why the browser tests do not run again on `main`:** the repository ruleset `main-merge` (no bypass) only lets
a pull request merge when it is **up to date with `main`** and its E2E tests and status check passed on its
latest commit, and it blocks direct pushes to `main`. The code that lands on `main` is therefore exactly the
code the pull request's browser tests ran on. If that ruleset is ever relaxed, the second run is needed again.

#### Automatic Code Review (GitHub Copilot)
- **Who and when**: GitHub Copilot reviews every pull request into `main`, drafts included, as soon as it is
  opened, with nobody requesting it. It reviews each pull request once. To get a new review after fixes,
  request it by hand (Reviewers → Copilot).
- **Advisory only**: Copilot leaves comments and never approves or requests changes. Its comments, resolved or
  not, do not block a merge: merging depends only on the tests and the status check above.
- **What guides it**: [`.github/copilot-instructions.md`](.github/copilot-instructions.md), which describes the
  project's layers and architecture rules, the tests a change needs, the OpenSpec and wiki conventions, and the
  public-repository rules. Copilot reads the file from the pull request's own branch, so a change to it applies
  to the pull request that makes it. The older Blazor instructions in `.github/instructions/` are excluded from
  code review.
- **Where it is set up**: the repository ruleset `Copilot review for default branch`. The review stops if that
  ruleset is turned off.

#### Pipeline Stages Breakdown

##### 🔨 Build Stage
- .NET 10 SDK setup and environment preparation
- NuGet package restoration and dependency resolution
- Release configuration compilation
- Build artifact generation and packaging

##### 🧪 Unit Testing Stage
- **Purpose**: Fast feedback on business logic and service layer
- **Framework**: xUnit with FluentAssertions and AutoFixture
- **Scope**: Service layer validation, input validation rules, utility functions
- **Execution**: Independent job running in parallel after build
- **Coverage**: 80%+ target for core business logic
- **Results**: TRX reports and code coverage analysis
- **Database tests**: the same job runs `Fiszki.DatabaseTests` against SQL Server in a container

##### 🎭 E2E Testing Stage (Playwright)
- **Purpose**: Full application workflow validation with real browser automation
- **Framework**: Playwright with Chrome/Firefox support
- **Environment**: Isolated application instance with **in-memory database**
- **Scope**: Complete user workflows from login to flashcard management
- **Execution**: Independent job requiring **application startup in test mode**; runs for **pull requests only**
- **Coverage**: Critical user paths and cross-browser compatibility
- **Results**: Test artifacts, screenshots, and application logs

##### 🚀 Deployment Stage
- **Azure Web App deployment** to production slot
- Database migration execution and validation
- Post-deployment health checks and monitoring
- Zero-downtime rolling deployment strategy

#### Continuous Deployment
- **Azure App Service**: Automatic deployment to Azure cloud on successful validation
- **Production Ready**: Live application available immediately after comprehensive testing
- **Database Migrations**: Automated schema updates during deployment
- **Health Checks**: Post-deployment verification and monitoring
- **Zero-Downtime**: Rolling deployment strategy

#### End-to-End Testing Details
- **Playwright Integration**: Modern browser automation framework
- **Test Environment**: Isolated application instance with **in-memory database**
- **Real Browser Testing**: Chrome/Firefox automation with **actual user interactions**
- **Application Modes**: Full testing in dedicated **test mode configuration**
- **Coverage**: Complete user workflows from login to flashcard management
- **Environment Variables**: Secure handling of test secrets and API keys

#### Monitoring & Alerts
- **Application Performance**: Response time and error tracking via Azure Monitor
- **Infrastructure**: Server health and resource usage monitoring
- **Deployment Status**: Real-time feedback on deployment success/failure
- **Test Results**: Comprehensive reporting with artifacts and logs

### Current Implementation
- **Trigger Strategy**: 
  - **Pull Requests**: Build + unit tests + E2E tests (merge gate), plus an advisory GitHub Copilot code review
  - **Main Branch Merge**: Build + unit tests + deployment to production (E2E tests already passed on the pull request)
- **Platform**: Azure App Services hosting with Azure SQL Database
- **Testing Framework**: xUnit + Playwright + EF Core InMemory for comprehensive coverage
- **Monitoring**: Azure Application Insights integration with custom dashboards

---

## Deployment

### Automated Deployment (Current)
The application uses a fully automated CI/CD pipeline:

1. **Code Push**: Developer merges to main branch
2. **Automated Build**: Azure DevOps/GitHub Actions builds the application
3. **Testing**: Unit tests (the browser tests already passed on the pull request)
4. **Database Updates**: Automatic migration deployment
5. **Azure Deployment**: Live deployment to Azure App Services
6. **Health Verification**: Automated post-deployment checks

### Live Application
- **Production URL**: Available on Azure App Services
- **Database**: Azure SQL Database
- **SSL/TLS**: Automatic HTTPS certificate management
- **Scaling**: Auto-scaling based on demand

### Deployment Architecture
- **App Service**: Blazor Server application hosting
- **Database**: Azure SQL Database
- **Storage**: Azure Blob Storage for static assets (planned)
- **CDN**: Azure CDN for performance optimization (planned)

---

## Environment Configuration

### Required Environment Variables
```bash
# Database
ConnectionStrings__FiszkiDatabase="Host=localhost;Database=fiszki;Username=user;Password=pass"

# AI Integration
OpenRouter__ApiKey="your-openrouter-api-key"               # optional: the application's key, the fallback for users without their own
OpenRouter__UserKeyEncryptionKey="<32 random bytes, base64>"  # needed to save personal keys (see Getting Started, step 4)
OpenRouter__BaseUrl="https://openrouter.ai/api/v1"

# Application
ASPNETCORE_ENVIRONMENT="Production"
ASPNETCORE_URLS="https://+:443;http://+:80"
```

### Optional Configuration
```bash
# AI generation: the answer is streamed card by card; it fails when no new part arrives for this long
OpenRouter__StreamIdleTimeout="00:00:30"

# Logging
Serilog__MinimumLevel="Information"

# Security
DataProtection__ApplicationName="Fiszki"
```

### OAuth Authorization Server (for MCP hosts)

The web app is an OAuth 2.1 authorization server (OpenIddict) so that MCP hosts such as Claude and
VS Code can act for a signed-in Fiszki user. Users sign in on `/oauth/signin` with their usual email and
password, allow the app on `/oauth/consent`, and can disconnect it on **Connected apps**. Design and
rules: `openspec/changes/add-oauth-authorization-server/` (after archiving: `openspec/specs/oauth-authorization`).

| Setting | Meaning |
|---|---|
| `OAuth__Issuer` | Public base address of the web app, e.g. `https://fiszki.azurewebsites.net/` |
| `OAuth__Resources__0` | Address of the MCP server's `/mcp` endpoint; access tokens are issued only for it |
| `OAuth__SigningKey` | RSA private key (2048 bits or more) that signs access tokens: the PEM text, or the PEM encoded in base64 on one line |
| `OAuth__EncryptionKey` | 256-bit key in base64 that encrypts codes and refresh tokens |
| `OAuth__PreRegisteredClients__N__ClientId` (`DisplayName`, `RedirectUris__M`) | Clients with plain ids; leave empty in production |

**Keys.** The keys are loaded straight into memory, without a certificate store, so they work on the Free
(F1) Windows plan, which has no user profile and cannot import PFX certificates. Keys generated at
startup would invalidate every token on each restart, so production always uses configured keys. Create
them and store the values as secrets, preferably as Azure Key Vault references in the Web App's
application settings:

```bash
openssl genpkey -algorithm RSA -pkeyopt rsa_keygen_bits:2048 -out signing.pem
base64 -i signing.pem | tr -d '\n'   # value of OAuth__SigningKey
openssl rand -base64 32              # value of OAuth__EncryptionKey
rm signing.pem
```

If a key is missing or unusable, the website still runs: OAuth addresses (`/connect/*`, `/oauth/*`, the
OAuth metadata and `/.well-known/jwks`) answer 503 and the log says which setting is wrong, without its
value. Replacing a key (rotation) ends every existing connection: tokens signed or encrypted with the
old key are no longer accepted, so users connect their apps again. Development and test mode use
ephemeral keys, so a local restart also disconnects local apps.

**HTTPS behind Azure.** Outside Development and Test the OAuth endpoints and the `/oauth` pages refuse
requests that the app does not see as HTTPS. Azure ends TLS in front of the app: on a Windows Web App the
app sees HTTPS by itself; on a Linux Web App set `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` so the
forwarded scheme is honoured. Check `https://<app>/.well-known/oauth-authorization-server` after the
first deploy: it must answer with the metadata, not with an HTTPS error.

**Outbound requests.** Clients identify themselves with a Client ID Metadata Document: the client id is an
HTTPS address (for example on `claude.ai` or `vscode.dev`) that the app fetches, with a 5-second and
5 KB limit, no redirects and no connections to private networks. The app must be able to make outbound
HTTPS requests.

**Migration.** The OAuth tables are part of the schema that `docs/migrations/` creates (see Database
Migrations). Locally, `dotnet ef database update ...` as above creates them; without them the website still
runs, but the OAuth pages fail and the log points to the migrations.

**Local development.** `appsettings.Development.json` pre-registers the client `fiszki-test-client` with
the redirect address `http://127.0.0.1/callback` and the resource `http://localhost:5300/mcp`. The
functional tests in `Features/OAuthAuthorization.feature` and `Features/ConnectedApps.feature` use it.

---

## MCP Server

`Fiszki.McpServer` is a [Model Context Protocol](https://modelcontextprotocol.io) server that lets AI
assistants such as Claude and VS Code read Fiszki data for a signed-in user. It runs as its own Azure Web
App, **`https://fiszki-mcp.azurewebsites.net/mcp`**, reads the same database as the website through
`Fiszki.Services`, and never changes any data. Design and rules: `openspec/changes/add-mcp-server/`.

### Tools

| Tool | Input | What it returns | Scope |
|---|---|---|---|
| `get_leaderboard` | `page` (optional, 30 users per page) | The ranking exactly as on the Leaderboard page (masked emails, points, flashcards, learned, progress) and the caller's own position and gap to the user above | `leaderboard:read` |
| `get_user_flashcards` | `email` (optional) | All flashcards of a user (active and learned, AI and manual, newest first, at most 1000). Without `email`, your own: the server knows you from the sign-in, so "show my flashcards" needs no email. With `email`, your own, or anyone's for an administrator; another user's email answers "No user with this email was found." | `flashcards:read` |

Every tool comes with an **MCP App** view, which hosts that support MCP Apps (such as Claude Desktop and
VS Code) show in the chat instead of text. Other hosts, Claude Code among them, get the same data as text.

| Tool | View | What it shows |
|---|---|---|
| `get_leaderboard` | `ui://fiszki/leaderboard.html` | Your place (position, points, flashcards, learned, progress bar, gap to the user above or "You lead the ranking") above a table of the page, with your row highlighted and the first three positions marked |
| `get_user_flashcards` | `ui://fiszki/flashcards.html` | The flashcards as cards that flip between question and answer, with All / Active / Learned filters |

The views are self-contained HTML files in `Fiszki.McpServer/ui/`, embedded in the assembly. A new tool
needs its own view: `ViewTests.EveryTool_HasAViewServedWithTheMcpAppsMimeType` fails without one.

### Signing in

The server is an OAuth protected resource. A host that connects without a token gets `401` with the
address of `/.well-known/oauth-protected-resource/mcp`, which names the Fiszki website as the
authorization server. The user then signs in on the Fiszki sign-in page and allows the app; see
[OAuth Authorization Server](#oauth-authorization-server-for-mcp-hosts). Apps can be disconnected on the
**Connected apps** page.

### Connecting

- **Claude** (claude.ai, Claude Desktop): Settings, Connectors, *Add custom connector*, URL
  `https://fiszki-mcp.azurewebsites.net/mcp`. Leave the advanced OAuth fields empty; Claude identifies
  itself with its client metadata document.
- **VS Code**: add the server to `.vscode/mcp.json` (or the user `mcp.json`) and start it from the MCP
  view; VS Code opens the Fiszki sign-in page in the browser:

  ```json
  {
    "servers": {
      "fiszki": { "type": "http", "url": "https://fiszki-mcp.azurewebsites.net/mcp" }
    }
  }
  ```

- **Claude Code**: `claude mcp add --transport http fiszki https://fiszki-mcp.azurewebsites.net/mcp`. It shows
  the text form; it does not render MCP App views.

### Configuration (`fiszki-mcp` Web App)

| Setting | Value |
|---|---|
| `OAuth__Issuer` | `https://fiszki.azurewebsites.net/` (with the trailing slash, as in the tokens) |
| `Mcp__ResourceUrl` | `https://fiszki-mcp.azurewebsites.net/mcp` (no trailing slash). The website's `OAuth__Resources__0` must hold exactly the same value |
| `ConnectionStrings__FiszkiDatabase` | The same database as the website |
| `ASPNETCORE_FORWARDEDHEADERS_ENABLED` | `true` (the app runs on Linux behind Azure's TLS front end) |

The app was created with the Azure CLI (`az webapp create` without `--domain-name-scope`), because the Azure
portal now always adds a hash and a region to new apps' host names. CI deploys it only when
`Fiszki.McpServer`, `Fiszki.Services`, `Fiszki.Database` or the workflow changed; a manual run of the
workflow on `main` with *deploy_mcp* forces a deploy. The publish profile is the repository secret
`AZURE_MCP_WEBAPP_PUBLISH_PROFILE`.

### Administrators

Administrators can read any user's flashcards through `get_user_flashcards`. There is no screen for roles;
give the role in the database, and every such read is logged with both user ids:

```sql
UPDATE users SET "Role" = 'Admin' WHERE lower("Email") = lower('someone@example.com');
```

The role is read on every call, so setting it back to `'Basic'` takes effect on the next call.

### Running locally

1. Apply the migrations to your local database (see [Database Migrations](#database-migrations)) and run the
   website (`dotnet run --project Fiszki.csproj`, http://localhost:5290).
2. Run the MCP server: `dotnet run --project Fiszki.McpServer/Fiszki.McpServer.csproj` (http://localhost:5300).
   `appsettings.Development.json` points it at the local database, at the website as issuer and at
   `http://localhost:5300/mcp` as its resource, which matches the website's development configuration.
3. Connect VS Code to `http://localhost:5300/mcp` as above.

Tests: `dotnet test Fiszki.McpServer.Tests` (the server in memory with test tokens) and the
`UserFlashcardsService` tests in `Fiszki.Tests`.

---

## Architecture

### Clean Architecture Principles
- **Separation of Concerns**: Clear layer boundaries
- **Dependency Inversion**: Abstractions over implementations
- **Testability**: Easy unit and integration testing
- **Maintainability**: Modular, extensible design

### Data Flow
1. **UI Layer**: Blazor components handle user interactions
2. **Service Layer**: Business logic and validation
3. **Data Layer**: Entity Framework Core and SQL Server (Azure SQL Database)
4. **External APIs**: OpenRouter for AI generation

### Security Model
- **Authentication**: Secure password-based authentication
- **Authorization**: User-specific data isolation
- **Data Protection**: Encrypted sensitive information
- **Input Validation**: Comprehensive input sanitization

---

## Security & Privacy

### Data Protection
- **Encryption**: Passwords hashed with BCrypt
- **Isolation**: User data strictly separated
- **Deletion**: Complete data removal on account deletion
- **Minimal Data**: Only necessary information collected

### GDPR Compliance
- **Right to Delete**: Full account and data removal
- **Data Portability**: Export functionality planned
- **Consent Management**: Clear privacy policies
- **Diagnostic Logs**: Logs identify a user only by account id and masked email address and never contain passwords, tokens, keys or flashcard content; they are kept for a limited time and are not an audit trail

---

## Contributing

We welcome contributions! Please see our [Contributing Guidelines](CONTRIBUTING.md) for details on:
- Code style and standards
- Pull request process
- Issue reporting
- Development setup

### Development Workflow
1. Fork the repository
2. Create a feature branch
3. Make your changes
4. Add/update tests
5. Submit a pull request

---

## Roadmap

### Current Phase (v1.0)
- ✅ Core flashcard functionality
- ✅ AI-powered generation
- ✅ User authentication
- ✅ Basic study sessions
- 🔄 Performance optimization
- 🔄 UI/UX improvements

### Next Phase (v1.1)
- 📋 Advanced spaced repetition algorithms
- 📋 Enhanced statistics and analytics
- 📋 Mobile-responsive improvements
- 📋 Bulk import/export features

### Future Enhancements
- 📋 Mobile applications (iOS/Android)
- 📋 Collaborative study groups
- 📋 Advanced search and filtering
- 📋 Gamification elements
- 📋 Multi-format content support
- 📋 Public API for integrations

---

## License

This project is licensed under the MIT License - see the [LICENSE](LICENSE) file for details.

---

## Support

- **Documentation**: [Wiki](https://github.com/bfijalk/Fiszki/wiki)
- **Issues**: [GitHub Issues](https://github.com/bfijalk/Fiszki/issues)
- **Discussions**: [GitHub Discussions](https://github.com/bfijalk/Fiszki/discussions)

---

*Built with ❤️ using .NET 10, Blazor Server, and modern web technologies.*
