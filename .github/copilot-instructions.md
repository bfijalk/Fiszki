# Copilot instructions for Fiszki

These instructions describe the Fiszki repository as it is now. Copilot code review reads them on every pull
request into `main`. The review is advisory: it never blocks a merge, so report what matters and leave out the
rest. If `.github/instructions/C# blazor web instructions.instructions.md` disagrees with this file, follow this
file. That older file predates most of the project and is excluded from code review.

## The project in brief

Fiszki is a flashcard learning app built on .NET 10. One solution, `Fiszki.sln`, holds two hosts that share two
libraries:

- **Website** (`Fiszki.csproj`): the Blazor Server UI in `Components/`, the sign-in state in `Authentication/`,
  and in `OAuth/` an OAuth authorization server (OpenIddict) that issues the tokens the MCP server accepts.
- **MCP server** (`Fiszki.McpServer/`): lets AI assistants read flashcards and the leaderboard through the tools
  in `Fiszki.McpServer/Tools/`.
- **`Fiszki.Services`**: the business logic. Contracts are in `Interfaces/`, implementations in `Services/`,
  commands in `Commands/`, FluentValidation validators in `Validation/` and exceptions in `Exceptions/`.
- **`Fiszki.Database`**: EF Core. `FiszkiDbContext`, entities in `Entities/` and entity configurations in
  `Configurations/`.

## What to look for, most important first

1. **Correctness bugs**: wrong logic, unhandled nulls, a missing `await`, blocking on async code (`.Result`,
   `.Wait()`), `async void` outside event handlers, and errors that are swallowed silently.
2. **Security**:
   - **Flashcard ownership.** Every flashcard operation is scoped to the acting user's id. A flashcard that
     belongs to someone else behaves as if it did not exist. There is one exception: a user with the role
     `UserRole.Admin` may read, never change, another user's flashcards through the MCP tool
     `get_user_flashcards`, and each such read is audit-logged with ids only. Flag any query or path that skips
     the user id, reveals that another user's flashcard exists, or lets anyone change another user's data.
   - **Other users' data.** Ordinary users see data about other users only on the leaderboard, and only as
     counts and a masked email, never flashcard content.
   - **MCP scopes.** `ScopeCheckMiddleware` in `Fiszki.McpServer/Authentication/` maps each tool name to the
     scope it needs. Flag a new or renamed tool that is not in that map, because it would run without a scope
     check.
   - **Validation.** Each command in `Fiszki.Services/Commands` has a FluentValidation validator in
     `Fiszki.Services/Validation`. Flag a new command without one, and checks that are made only in the UI.
   - **Logs.** Flag secrets, tokens and passwords written to logs, and raw exception text shown to users.
3. **Missing tests** (see "Tests a change needs").
4. **Broken architecture rules** (see "Architecture rules").
5. **Public repository hygiene** (see "Public repository").

## Architecture rules

The architecture tests in `Fiszki.ArchitectureTests` enforce these rules, and CI fails when one breaks. Point
out a violation in the review anyway, naming the rule, so the author does not have to wait for CI. Never suggest
narrowing a rule or adding an exception to make the tests pass: the rules describe the intended architecture.

Layers (`LayerTests.cs`):
- The website and the MCP server do not depend on each other. They share only `Fiszki.Services` and
  `Fiszki.Database`.
- Blazor components (`Fiszki.Components`) and MCP tools (`Fiszki.McpServer.Tools`) do not reference
  `Fiszki.Database`.
- The hosts do not read or write data themselves: they do not use `Fiszki.Database.Entities` and do not call
  `FiszkiDbContext` methods. Queries belong in `Fiszki.Services`. Registering the context, for example with
  `AddDbContext` or OpenIddict's `UseDbContext`, is allowed.
- Outside `Program` (the composition root), the hosts use services only through their interfaces, never the
  classes in `Fiszki.Services.Services`.
- Blazor components do not depend on a concrete `AuthenticationStateProvider`. They read the user through
  `AuthenticationStateProvider` and change it through an interface.
- `Fiszki.Services` does not depend on ASP.NET Core (`Microsoft.AspNetCore.*`).
- Service contracts (`Fiszki.Services.Interfaces`, `Models`, `Commands`, `Exceptions`) do not expose database
  types.
- There are no dependency cycles between namespaces.

Conventions (`ConventionTests.cs`):
- Classes in `Fiszki.Services.Services` whose names end in `Service` implement an interface from
  `Fiszki.Services.Interfaces`.
- FluentValidation validators live in `Fiszki.Services.Validation` and their names end with `Validator`.
- EF Core entity configurations live in `Fiszki.Database.Configurations` and their names end with
  `Configuration`.
- Exception class names end with `Exception`. The exceptions of `Fiszki.Services` live in
  `Fiszki.Services.Exceptions`.
- Interface names start with `I`.

## Tests a change needs

A change in behavior comes with tests in the same pull request:
- Service logic, validators and the OAuth server go in `Fiszki.Tests` (xUnit, FluentAssertions, AutoFixture,
  Moq, EF Core InMemory).
- MCP tools, their scopes and their output go in `Fiszki.McpServer.Tests`.
- A flow a user can see in the browser gets a scenario in a `.feature` file under
  `Fiszki.FunctionalTests/Features` (SpecFlow with Playwright).
- A new layer or convention rule gets a test in `Fiszki.ArchitectureTests`.

Flag behavior changes that have no tests, and tests that assert nothing meaningful. Do not ask for tests of
trivial code.

## OpenSpec and the wiki

- Behavior changes go through OpenSpec. Each change lives in `openspec/changes/<name>/` (proposal, design,
  specs, tasks), and the current requirements are in `openspec/specs/`. When a pull request carries a change,
  check the code against that change's specs and design, and flag where they differ. Code comments often cite
  the spec requirement or design decision they implement. Flag a comment that the code no longer matches.
- `wiki/` is kept by agents through the wiki skills in `.claude/skills/`, under the rules in `wiki/SCHEMA.md`.
  Do not suggest editing wiki pages by hand. Do flag a wiki statement that the pull request's code
  contradicts.

## Public repository

This repository is public.
- Anywhere in the pull request (code, configuration, comments, documents), flag secrets, keys, tokens,
  passwords, connection strings and deployment credentials such as publish profiles.
- In the README, the wiki and in-app pages, also flag hosting plans or tiers, details of how the hosting
  resources are configured (sizes, regions, network rules, TLS settings, deployment slots, app settings) and
  security thresholds such as rate-limit or lockout values. Naming a service and saying what it does is fine.

## How to write review comments

- Write in English.
- Write one comment per problem, on the line it concerns, and give the reason and a concrete fix.
- Skip formatting, naming taste and other style points that the compiler and analyzers already enforce.
- Do not review generated or build output: `bin/`, `obj/`, `TestResults/` and the SpecFlow-generated
  `*.feature.cs` files.
