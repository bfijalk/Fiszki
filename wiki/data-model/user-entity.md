---
title: User entity
type: data-model
summary: The users table and User entity: fields, the case-insensitive unique email, role and active flag, card counters, the encrypted own OpenRouter key and its last four characters, relations and delete cascade, how the OAuth tables refer to a user, and which fields the application (website, OAuth server, MCP server, Account page) actually uses or changes.
tags: [user, users, entity, table, database, email, unique, citext, role, admin, administrator, active, inactive, counters, password-hash, password-change, openrouter-key, own-key, encrypted, last-four, account, cascade, leaderboard, mcp, oauth, openiddict, subject, authorizations, tokens, connected-apps]
sources:
  - Fiszki.Database/Entities/User.cs
  - Fiszki.Database/Configurations/UserConfiguration.cs
  - Fiszki.Database/Migrations/20251014085238_InitialCreate.cs
  - Fiszki.Services/Models/UserDto.cs
  - Fiszki.Services/Interfaces/IUserService.cs
  - Fiszki.Services/Services/UserService.cs
  - Fiszki.Services/Services/LoginAttemptLimiter.cs
  - Authentication/CustomAuthStateProvider.cs
  - Fiszki.Services/Services/TestDataSeeder.cs
  - Fiszki.Services/Services/LeaderboardService.cs
  - Fiszki.Services/Services/UserFlashcardsService.cs
  - Fiszki.McpServer/Authentication/McpAuthenticationSetup.cs
  - OAuth/Endpoints/AuthorizationEndpoint.cs
  - OAuth/Endpoints/TokenEndpoint.cs
  - OAuth/ConnectedApps/ConnectedAppsService.cs
  - Components/Pages/OAuth/SignIn.razor
  - Components/Pages/OAuth/Consent.razor
  - Fiszki.Database/FiszkiDbContext.cs
  - Fiszki.Database/Migrations/20261203142455_AddOpenIddict.cs
  - README.md
  - Fiszki.Database/Migrations/20261222140740_AddUserOpenRouterKey.cs
  - Fiszki.Services/Services/UserOpenRouterKeyService.cs
  - Fiszki.Services/Services/UserSecretProtector.cs
  - Fiszki.Services/Services/AiGeneration/AiGenerationAvailability.cs
  - Components/Pages/Account.razor
verified_commit: 093e88ab30eeef6948c48d9d461eac98b16e2019
confidence: high
---

# User entity

## Entity

A user is one person's account. It is stored in the `users` table and mapped from
`Fiszki.Database/Entities/User.cs` `User`. It owns that person's flashcards and learning-progress
records.

## Fields

| Field | Type | Constraints | Meaning |
|---|---|---|---|
| `Id` | GUID (`uuid`) | primary key | User identifier; becomes the user id on every flashcard |
| `Email` | `citext` | required, **unique** | Login name; compared ignoring letter case by the database |
| `PasswordHash` | `text` | required | BCrypt hash of the password; never returned by the service |
| `Role` | enum stored as `text` (`Basic`, `Admin`) | required | Account role; default `Basic` |
| `IsActive` | `boolean` | required | Whether the account may sign in; default true |
| `TotalCardsGenerated` | `integer` | required | Intended count of AI cards generated |
| `TotalCardsAccepted` | `integer` | required | Intended count of AI cards accepted |
| `CreatedAt` | `timestamp with time zone` | column `created_at` | Creation time (UTC) |
| `UpdatedAt` | `timestamp with time zone` | column `updated_at` | Last change time (UTC) |
| `OpenRouterKeyEncrypted` | `text` | nullable | The user's own OpenRouter API key, encrypted (base64 of version, nonce, ciphertext, tag); null when none is saved |
| `OpenRouterKeyLastFour` | `character varying(4)` | nullable | The last four characters of that key, for showing it as `sk-or-v1-...ab12`; null when none is saved |

The email column is unique through an index
(`Fiszki.Database/Configurations/UserConfiguration.cs` `Configure`) and its type `citext` is a
PostgreSQL case-insensitive text type, so "A@x.com" and "a@x.com" are the same address in the
database. The service passes the data to pages as a DTO without the hash
(`Fiszki.Services/Models/UserDto.cs` `UserDto`).

## Relations

- **Flashcards:** one user, many flashcards. Deleting the user deletes their flashcards, see
  [[flashcard-entity]].
- **Learning progress:** one user, many records. Deleting the user deletes them, see
  [[learning-progress-entity]].
- **OAuth authorizations and tokens (no foreign key).** The OpenIddict tables of the OAuth server
  (`OpenIddictAuthorizations`, `OpenIddictTokens`, next to `OpenIddictApplications` and
  `OpenIddictScopes`) live in the same database (`Fiszki.Database/FiszkiDbContext.cs` `OnModelCreating`,
  `UseOpenIddict`). They name a user only by the user id written as text in their `Subject` column;
  there is no foreign key to `users` (`Fiszki.Database/Migrations/20261203142455_AddOpenIddict.cs`
  `Up`). The database therefore does not check that the subject is an existing user, and deleting a
  user would not remove that user's authorizations and tokens (no code deletes users). The migration
  does not change the `users` table. The Connected apps page finds a user's apps by this subject
  (`OAuth/ConnectedApps/ConnectedAppsService.cs` `ListAsync`), see [[connected-apps]]; the tables
  themselves are described in [[oauth-authorization]].

## Lifecycle

- **Created** by registration, see [[user-registration]]: role `Basic`, active, counters 0, both
  times set to now, email kept as typed.
- **Changed only from the Account page** ([[account-settings]], since change
  `add-account-panel-and-ai-availability`, archived on 2026-12-22): a password change writes a new
  `PasswordHash` (`Fiszki.Services/Services/UserService.cs` `ChangePasswordAsync`), and saving or removing
  the user's own OpenRouter key writes `OpenRouterKeyEncrypted` and `OpenRouterKeyLastFour`
  (`Fiszki.Services/Services/UserOpenRouterKeyService.cs` `SaveAsync`, `RemoveAsync`); each sets
  `UpdatedAt`. Nothing changes the email, the role or the active flag, and there is no account deletion.
- **The own OpenRouter key.** `OpenRouterKeyEncrypted` holds the key encrypted with AES-256-GCM and the
  user id as associated data (`Fiszki.Services/Services/UserSecretProtector.cs` `Protect`), so the value
  cannot be read without the application's encryption key or under another user's id;
  `OpenRouterKeyLastFour` keeps the last four characters in clear for the shortened display. Both are null
  when no key is saved. AI generation reads and decrypts the key for its user
  (`Fiszki.Services/Services/AiGeneration/AiGenerationAvailability.cs` `ResolveKey`); a value that cannot be
  decrypted counts as no key. See [[ai-generation-availability]].
- **`Role` matters in one place only.** On the website the role is put in the login claims but nothing
  checks it, so an `Admin` can do exactly what a `Basic` user can there (see [[authentication-session]]).
  The MCP tool `get_user_flashcards` reads the role from the database on every call and lets an `Admin`
  read any user's flashcards (`Fiszki.Services/Services/UserFlashcardsService.cs` `GetByEmailAsync`; see
  [[mcp-flashcards-tool]]). No screen sets the role: seeded test data contains an `Admin`, and
  `README.md` (section "Administrators") gives the SQL that makes a user an administrator by hand.
- **`IsActive` is only read** when signing in on the Login page or on the OAuth sign-in page (both through
  `Fiszki.Services/Services/UserService.cs` `LoginAsync`, where an inactive account with the right password
  also counts as a failed attempt, see [[user-login-and-logout]] and [[login-throttling]]), by the [[leaderboard]],
  which leaves inactive users out, by the MCP server, which refuses the access token of a user who
  is missing or inactive on every request
  (`Fiszki.McpServer/Authentication/McpAuthenticationSetup.cs` `RequireActiveUserAsync`, through
  `Fiszki.Services/Services/UserService.cs` `IsActiveAsync`; see [[mcp-server]]), and by the website's
  OAuth server, which gives such a user no authorization code and refuses their refresh token
  (`OAuth/Endpoints/AuthorizationEndpoint.cs` `ActiveUserIdAsync`, `OAuth/Endpoints/TokenEndpoint.cs`
  `IsActiveAsync`). Nothing sets it to false.
- **The counters are never updated.** Generating or saving flashcards does not change them; they hold
  only the numbers set for seeded test users, see [[ai-flashcard-generation]].
- **What the OAuth server uses of a user.** The OAuth sign-in page checks the email and password like the
  Login page and puts the user's `Id` and `Email` in its short-lived sign-in cookie
  (`Components/Pages/OAuth/SignIn.razor` `SignInAsync`); the consent page shows that email as the signed-in
  account (`Components/Pages/OAuth/Consent.razor` `OnInitializedAsync`). The authorization and token
  endpoints use `Id` and `IsActive` (above). Access tokens carry only the user id as subject, never the
  email (`OAuth/Endpoints/AuthorizationEndpoint.cs` `CreatePrincipal`). The OAuth server does not read
  `Role` or the counters. See [[oauth-authorization]].
- **The failed sign-in block is not stored on the user.** Blocking an email after too many failed
  attempts changes no field: the count lives in the application's memory, keyed by the email, and works
  the same for an email that has no account (`Fiszki.Services/Services/LoginAttemptLimiter.cs`
  `LoginAttemptLimiter`; see [[login-throttling]]). It is not an account lock and does not touch `IsActive`.
- **Lookup by id.** `Fiszki.Services/Services/UserService.cs` `GetByIdAsync` loads the signed-in user in
  the authorization endpoint and the user of a refresh token in the token endpoint (see above), and the
  Account page uses it to show the email (`Components/Pages/Account.razor` `OnInitializedAsync`). An unknown id is an error there, so both endpoints
  turn it into "not active"; the MCP server's check uses `IsActiveAsync` instead, which answers false.
- **Read by the leaderboard.** The [[leaderboard]] lists active users by their masked `Email`, using `IsActive` and
  `CreatedAt`; it does not use the two counters (points are counted from the flashcards). In test mode the
  seeder also creates 31 active users without flashcards for it
  (`Fiszki.Services/Services/TestDataSeeder.cs` `CreateLeaderboardFillerUsers`), and the user
  `rejectedkey@example.com`, whose own key is the made-up `RejectedSeededKey`, for the browser tests of
  [[ai-generation-availability]].

## Discrepancies

The historical database plan (db-plan.md in the old `.ai` folder) describes the same fields but
differs in form. The code wins.

- **Role type.** The plan uses a PostgreSQL enum with lower-case values `basic` and `admin`; the
  code stores the role as text with the values `Basic` and `Admin`.
- **Column names and defaults.** The plan uses snake_case names and database defaults (generated id,
  current time, default role, active, zero counters); the migration uses names such as `Email` and
  `PasswordHash` (only the two timestamps are snake_case) and sets no database defaults, so the
  application supplies all values.
- **Credentials and counters.** See [[credential-rules]] and [[ai-flashcard-generation]].

## Related

- [[user-registration]]
- [[user-login-and-logout]]
- [[credential-rules]]
- [[flashcard-entity]]
- [[learning-progress-entity]]
- [[authentication-session]]
- [[leaderboard]]
- [[mcp-flashcards-tool]]
- [[mcp-server]]
- [[oauth-authorization]]
- [[connected-apps]]
- [[login-throttling]]
- [[account-settings]]
- [[ai-generation-availability]]
