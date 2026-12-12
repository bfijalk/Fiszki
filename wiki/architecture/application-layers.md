---
title: Application layers and request flow
type: architecture
summary: How the Fiszki Blazor Server app is layered (UI, services, database), how the UI reaches services without an HTTP API, the only HTTP endpoints (OAuth), the second host that reuses the services (the MCP server), how the user identity flows, and which database provider is used.
tags: [architecture, layers, blazor, services, dependency-injection, authentication, claims, database, test-mode, no-api, endpoints, oauth, mcp, hosts]
sources:
  - Program.cs
  - Fiszki.Services/DependencyInjection.cs
  - Fiszki.Services/Services/CustomAuthStateProvider.cs
  - Components/Pages/Flashcards.razor
  - OAuth/OAuthServerSetup.cs
  - Fiszki.McpServer/Program.cs
verified_commit: 33cc036de2525b64c41e96161b3028e7136e4985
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
endpoints itself (`OAuth/OAuthServerSetup.cs` `MapFiszkiOAuthEndpoints`), and OpenIddict also
answers token revocation and the server metadata under `/.well-known/`
(`OAuth/OAuthServerSetup.cs` `AddFiszkiOAuthServer`). The OAuth server comes from change
`add-oauth-authorization-server`, which this wiki does not describe yet.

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
 PostgreSQL (Npgsql)   or   in-memory provider in test mode
```

- **UI and host:** `Program.cs` registers Razor components with interactive server render mode.
  Styling is mixed: the Flashcards page uses plain Bootstrap markup, while other pages (for
  example the login, home and generation pages) use MudBlazor components.
- **Services:** `Fiszki.Services/DependencyInjection.cs` `AddFiszkiServices` registers
  validators and services as scoped, including `IFlashcardService` mapped to `FlashcardService`, `ILeaderboardService` mapped to
  `LeaderboardService` (see [[leaderboard]]) and `IUserFlashcardsService` mapped to `UserFlashcardsService`,
  which only the MCP server calls (see [[mcp-flashcards-tool]]). The login attempt limiter is a singleton.
  `Program.cs` calls it once at startup, and so does `Fiszki.McpServer/Program.cs`.
- **Database:** `FiszkiDbContext` is registered in `Program.cs`. Entities are mapped by
  configuration classes found in the database assembly.

## Interactions

- **Who is the user.** (The login state itself is an in-memory object per browser connection, see
  [[authentication-session]].) `Fiszki.Services/Services/CustomAuthStateProvider.cs`
  `CustomAuthStateProvider` builds the claims of the signed-in user, including
  `NameIdentifier` (the user id), `Name` (email) and `Role`. Pages read the `NameIdentifier`
  claim and pass the user id to services, see [[flashcard-ownership]].
- **Second host.** `Fiszki.McpServer/Program.cs` registers the same `FiszkiDbContext` and calls the same
  `AddFiszkiServices`, so the MCP tools apply the same rules as the pages. It is a separate process and
  Azure Web App; it only reads. See [[mcp-server]].
- **Outbound AI call.** The application has no HTTP API for its pages, but it makes one outbound
  HTTP call: the generation service calls OpenRouter, see [[openrouter-integration]]. Generation
  runs as a background job inside the service, see [[generation-job-flow]].
- **Protected pages.** A page is protected with the `Authorize` attribute, for example
  `Components/Pages/Flashcards.razor` `Authorize`.

## Configuration and wiring

- **What happens at startup** (database check, test-mode seeding, no migrations) and how the code is
  built and deployed are in [[ci-cd-and-startup]].
- **Database provider.** In normal runs the app uses PostgreSQL through Npgsql with the
  connection string `FiszkiDatabase`. In **test mode** it uses an in-memory database named
  `FiszkiTestDb`. Test mode is on when the environment is `Test`, the `TestMode` setting is
  true, or the app is started with `--test-mode`. (`Program.cs` `isTestMode`)

## Related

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
