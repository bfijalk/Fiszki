---
title: Application layers and request flow
type: architecture
summary: How the Fiszki Blazor Server app is layered (UI, services, database), how the UI reaches services without an HTTP API, the only HTTP endpoints (OAuth, plus /metrics in development and test), the second host that reuses the services (the MCP server), how the user identity flows, which database provider is used, and which layer rules the architecture tests enforce.
tags: [architecture, layers, blazor, services, dependency-injection, authentication, claims, database, sql-server, azure-sql, test-mode, no-api, endpoints, oauth, mcp, hosts, architecture-tests, archunit, archunitnet, layer-rules, dependency-rules, namespace-cycles, user-session, telemetry, metrics, outbound-calls]
sources:
  - Program.cs
  - Fiszki.Services/DependencyInjection.cs
  - Authentication/CustomAuthStateProvider.cs
  - Authentication/IUserSession.cs
  - Components/Pages/Flashcards.razor
  - OAuth/Setup/OAuthServerSetup.cs
  - OAuth/OAuthPaths.cs
  - Fiszki.McpServer/Program.cs
  - Observability/TelemetrySetup.cs
  - Fiszki.McpServer/Observability/TelemetrySetup.cs
  - Fiszki.ArchitectureTests/FiszkiArchitecture.cs
  - Fiszki.ArchitectureTests/LayerTests.cs
  - Fiszki.ArchitectureTests/ConventionTests.cs
  - Fiszki.Services/Hosting/FiszkiServicesHostOptions.cs
  - AiGeneration/AiGenerationStartup.cs
  - Components/Shared/AiUnavailableReason.razor
  - Components/Pages/GeneratePage.razor
  - Components/Pages/Login.razor
  - Components/Pages/Home.razor
verified_commit: 4ff449cb51120d79e1fba0f028fe9959aa465f9d
confidence: high
---

# Application layers and request flow

This page covers only what the flashcard features rely on. It does not describe the whole
system.

## Responsibility

Fiszki is a **Blazor Server** application with interactive server components. Pages call
domain services directly: there is no HTTP API between the UI and the services, and the pages
inject service interfaces. The website's other HTTP endpoints all belong to its OAuth
authorization server and serve AI hosts, not the pages: it maps the authorization and token
endpoints itself (`OAuth/Setup/OAuthServerSetup.cs` `MapFiszkiOAuthEndpoints`; the paths are in
`OAuth/OAuthPaths.cs` `OAuthPaths`), and OpenIddict also answers token revocation and the server
metadata under `/.well-known/` (`OAuth/Setup/OAuthServerSetup.cs` `AddFiszkiOAuthServer`). The OAuth server comes from change
`add-oauth-authorization-server`; how it works is described in [[oauth-authorization]], and the
page that lets a user take that access away in [[connected-apps]]. Only in the Development and Test
environments, both applications also serve `/metrics` for the local monitoring stack
(`Observability/TelemetrySetup.cs` `MapFiszkiMetrics`; see [[local-observability]]).

A **second application**, the MCP server (`Fiszki.McpServer`), uses the same services and
database for AI assistants; see [[mcp-server]].

## Structure

```
 Components/Pages/*.razor          UI (Razor components), inject service interfaces
        |  direct calls (no HTTP API)
        v
 Fiszki.Services                   services, commands, FluentValidation validators
        |  Entity Framework Core
        v
 Fiszki.Database (FiszkiDbContext) entities, configurations, migrations
        |
        v
 SQL Server (Azure SQL Database)   or   in-memory provider in test mode
```

- **UI and host:** `Program.cs` registers Razor components with interactive server render mode.
  Styling is mixed: most pages (Flashcards, Generate, Leaderboard, Account) use plain Bootstrap markup,
  while the login and home pages use MudBlazor components. The Generate page moved from MudBlazor to
  Bootstrap on 2026-12-24 (change `refresh-generate-page-with-live-progress`, see [[ai-flashcard-generation]]).
- **Services:** `Fiszki.Services/DependencyInjection.cs` `AddFiszkiServices` registers
  validators and services as scoped, including `IFlashcardService` mapped to `FlashcardService`, `ILeaderboardService` mapped to
  `LeaderboardService` (see [[leaderboard]]) and `IUserFlashcardsService` mapped to `UserFlashcardsService`,
  which only the MCP server calls (see [[mcp-flashcards-tool]]). The login attempt limiter is a singleton (see [[login-throttling]]).
  It also decides, once at startup, the encryption of users' OpenRouter keys (`IUserSecretProtector`, a
  singleton) and whether the fake AI model is used, and registers the AI availability, the proposal
  generator and the own-key service (see [[ai-generation-availability]] and [[account-settings]]).
  `Program.cs` calls it once at startup with its host options
  (`Fiszki.Services/Hosting/FiszkiServicesHostOptions.cs` `FiszkiServicesHostOptions`: test mode,
  Development), and so does `Fiszki.McpServer/Program.cs` with the defaults. The options record lives in its
  own namespace `Fiszki.Services.Hosting`, because the root namespace `Fiszki.Services` (the registration)
  and `Fiszki.Services.Services` would otherwise form a cycle, which the architecture tests forbid.
- **Startup messages about AI:** `AiGeneration/AiGenerationStartup.cs` `LogAiGenerationSetup` (website only)
  logs a missing application key, an ignored fake-model setting and an unusable encryption key; it reads
  status records from `Fiszki.Services.Models` because website code may not depend on
  `Fiszki.Services.Services`.
- **Shared UI piece:** `Components/Shared/AiUnavailableReason.razor`, used by the Generate and Flashcards
  pages.
- **Database:** `FiszkiDbContext` is registered in `Program.cs`. Entities are mapped by
  configuration classes found in the database assembly.
- **Telemetry:** each host has its own `Observability/TelemetrySetup.cs` (website, namespace
  `Fiszki.Observability`; the MCP server has `Fiszki.McpServer/Observability/TelemetrySetup.cs`), called
  only from `Program`, because the hosts share nothing but the services and the database and the services
  may not depend on ASP.NET Core. It collects metrics and traces in Development and Test only, see
  [[local-observability]].
- **Login state:** the per-connection login state belongs to the website, not to `Fiszki.Services`:
  `Authentication/CustomAuthStateProvider.cs` and `Authentication/IUserSession.cs`, see
  [[authentication-session]].

## Interactions

- **Who is the user.** (The login state itself is an in-memory object per browser connection, see
  [[authentication-session]].) `Authentication/CustomAuthStateProvider.cs`
  `CustomAuthStateProvider` builds the claims of the signed-in user, including
  `NameIdentifier` (the user id), `Name` (email) and `Role`. Pages sign the user in and out through
  `Authentication/IUserSession.cs` `IUserSession`, read the `NameIdentifier` claim and pass the user
  id to services, see [[flashcard-ownership]].
- **Second host.** `Fiszki.McpServer/Program.cs` registers the same `FiszkiDbContext` and calls the same
  `AddFiszkiServices`, so the MCP tools apply the same rules as the pages. It is a separate process and
  Azure Web App; it only reads. See [[mcp-server]].
- **Outbound calls.** The application has no HTTP API for its pages, but it makes outbound HTTP
  calls: the generation service calls OpenRouter, and the AI availability checks keys with OpenRouter, see
  [[openrouter-integration]] (generation runs as a background job inside the service, see
  [[generation-job-flow]]); the OAuth server fetches client
  metadata documents, see [[oauth-authorization]]; and in Development or Test, when an OTLP endpoint is
  configured, both applications send their traces to the local monitoring stack, see
  [[local-observability]].
- **Protected pages.** A page is protected with the `Authorize` attribute, for example
  `Components/Pages/Flashcards.razor` `Authorize`.

## Enforced layer rules

`Fiszki.ArchitectureTests` reads the compiled website, MCP server, services and database assemblies
with ArchUnitNET and fails when code breaks a rule; CI runs it in the unit-test job, see
[[ci-cd-and-startup]]. The rules state the intended architecture, not the code as it happens to be: a
failing rule names code to fix (`Fiszki.ArchitectureTests/LayerTests.cs` `LayerTests`). The direction
between the projects themselves (hosts, then services, then database) is not tested there, because
the project references already enforce it.

- **The two hosts are independent.** The website and the MCP server never use each other's types
  (`Fiszki.ArchitectureTests/LayerTests.cs` `Website_does_not_depend_on_the_MCP_server`,
  `MCP_server_does_not_depend_on_the_website`).
- **No database in the presentation.** Blazor components and MCP tools never reference
  `Fiszki.Database` (`Fiszki.ArchitectureTests/LayerTests.cs`
  `Blazor_components_and_MCP_tools_do_not_reference_the_database`).
- **Hosts do not query data.** No type of either host uses an entity or a member of `FiszkiDbContext`;
  registering the context, for the app or for OpenIddict, is allowed (`Fiszki.ArchitectureTests/LayerTests.cs`
  `Hosts_do_not_read_or_write_data_themselves`).
- **Hosts use services through interfaces.** Outside the composition root (`Program`), host code never
  uses a class from `Fiszki.Services.Services` (`Fiszki.ArchitectureTests/LayerTests.cs`
  `Hosts_use_services_through_their_interfaces`), and Blazor components never depend on a concrete
  authentication state provider (`Fiszki.ArchitectureTests/LayerTests.cs`
  `Blazor_components_do_not_depend_on_a_concrete_authentication_state_provider`).
- **Services stay free of the web.** `Fiszki.Services` does not depend on ASP.NET Core
  (`Fiszki.ArchitectureTests/LayerTests.cs` `Services_do_not_depend_on_ASP_NET_Core`), and its
  interfaces, models, commands, DTOs and exceptions never expose database types
  (`Fiszki.ArchitectureTests/LayerTests.cs` `Service_contracts_do_not_expose_database_types`).
- **No namespace cycles** under `Fiszki`, a parent namespace and its sub-namespaces included
  (`Fiszki.ArchitectureTests/LayerTests.cs` `Namespaces_are_free_of_cycles`). This is why the OAuth
  wiring lives in `Fiszki.OAuth.Setup`, above the endpoints and handlers it registers, while the
  endpoint paths sit in `Fiszki.OAuth`.
- **Conventions.** Classes named `*Service` in `Fiszki.Services.Services` implement an interface from
  `Fiszki.Services.Interfaces`, validators live in `Fiszki.Services.Validation`, EF Core configurations
  in `Fiszki.Database.Configurations`, exception classes end with `Exception` (those of the services
  live in `Fiszki.Services.Exceptions`), and interfaces start with `I`
  (`Fiszki.ArchitectureTests/ConventionTests.cs` `ConventionTests`).
- **Blind spot.** The rules read compiled code, so a dependency only through a constant, which the
  compiler copies into the caller, is invisible to them.

## Configuration and wiring

- **What happens at startup** (database check, test-mode seeding, no migrations) and how the code is
  built and deployed are in [[ci-cd-and-startup]].
- **Database provider.** In normal runs the app uses SQL Server (Azure SQL Database when deployed)
  through the EF Core SQL Server provider, with retries on transient failures and the connection string
  `FiszkiDatabase`. In **test mode** it uses an in-memory database named `FiszkiTestDb`. Test mode is on when
  the environment is `Test`, the `TestMode` setting is true, or the app is started with `--test-mode`.
  (`Program.cs` `isTestMode`) The schema, the model conventions and the database tests are in [[database]].
  Until 2026-12-23 the provider was PostgreSQL through Npgsql.

## Related

- [[database]]
- [[flashcard-deletion]]
- [[authentication-session]]
- [[ci-cd-and-startup]]
- [[site-navigation]]
- [[ai-flashcard-generation]]
- [[openrouter-integration]]
- [[generation-job-flow]]
- [[flashcard-ownership]]
- [[flashcard-entity]]
- [[mcp-server]]
- [[local-observability]]
