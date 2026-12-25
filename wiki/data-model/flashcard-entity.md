---
title: Flashcard entity
type: data-model
summary: The flashcards table and Flashcard entity: fields including the nullable archived-at time that marks a flashcard as learned, ownership by a user, creation source, tags, and delete cascade rules.
tags: [sql-server, tags-json, flashcards, entity, table, database, schema, tags, creation-source, cascade, ef-core, leaderboard, points, archived, archived-at, learned, migration]
sources:
  - Fiszki.Database/Entities/Flashcard.cs
  - Fiszki.Database/Configurations/FlashcardConfiguration.cs
  - Fiszki.Database/Migrations/20261223132210_InitialCreate.cs
  - Fiszki.Database/UtcDateTimeConverter.cs
  - Fiszki.Database/Configurations/LearningProgressConfiguration.cs
  - Fiszki.DatabaseTests/DateAndTagTests.cs
  - Fiszki.Database/Entities/User.cs
  - Fiszki.Services/Services/FlashcardService.cs
  - Fiszki.Services/Services/GenerationService.cs
  - Fiszki.Services/Mapping/FlashcardMapper.cs
  - Fiszki.Services/Services/LeaderboardService.cs
verified_commit: 4ff449cb51120d79e1fba0f028fe9959aa465f9d
confidence: high
---

# Flashcard entity

## Entity

A flashcard is one question and answer pair owned by a user. It is stored in the
`flashcards` table and mapped from `Fiszki.Database/Entities/Flashcard.cs` `Flashcard`.

## Fields

| Field | Type | Constraints | Meaning |
|---|---|---|---|
| `Id` | GUID (`uniqueidentifier`) | primary key | Flashcard identifier |
| `UserId` | GUID (`uniqueidentifier`) | indexed, required | Owner, see [[flashcard-ownership]] |
| `FrontContent` | `nvarchar(max)` | required | Question (front side) |
| `BackContent` | `nvarchar(max)` | required | Answer (back side) |
| `CreationSource` | enum stored as `nvarchar(max)` (`Ai`, `Manual`) | column `creation_source` | How the flashcard was created |
| `AiModel` | `nvarchar(max)`, nullable | column `ai_model` | AI model that produced it, for AI flashcards |
| `OriginalTextHash` | `nvarchar(max)`, nullable | column `original_text_hash` | Hash of the source text it was generated from |
| `Tags` | list of strings, stored as a JSON list (`nvarchar(max)`) | column `tags` | Free-form tags, kept in their order |
| `CreatedAt` | `datetime2` | column `created_at` | Creation time (UTC; read back as UTC, see [[database]]) |
| `UpdatedAt` | `datetime2` | column `updated_at` | Last change time (UTC) |
| `ArchivedAt` | `datetime2`, nullable | column `archived_at` | When the user marked the flashcard as learned; null while it is active, see [[flashcard-archiving]] |

Column names for the text fields, tags, timestamps and the archive time are snake_case, set in
`Fiszki.Database/Configurations/FlashcardConfiguration.cs` `Configure`. Column types are
from the migration `Fiszki.Database/Migrations/20261223132210_InitialCreate.cs` `InitialCreate`. The text
columns are unbounded `nvarchar(max)`: the table itself sets no length limit. Tags are an EF Core primitive
collection, which the SQL Server provider stores as a JSON list. No query filters on them
(`Fiszki.DatabaseTests/DateAndTagTests.cs` `Tags_ComeBackInTheirOrder`). Until change
`move-database-to-azure-sql` (2026-12-23) they were a PostgreSQL `text[]` array and the times were
`timestamp with time zone`.

## Relations

- **User (many flashcards to one user):** required. Deleting the user deletes their
  flashcards (`DeleteBehavior.Cascade`).
  (`Fiszki.Database/Configurations/FlashcardConfiguration.cs` `Configure`)
- **Learning progress (one flashcard to at most one record):** see [[learning-progress-entity]].
  Deleting the flashcard deletes its learning-progress record.

The same cascade rules are in the migration
(`Fiszki.Database/Migrations/20261223132210_InitialCreate.cs` `ReferentialAction`). Deleting a flashcard, and a user
deleted directly in the database, take the learning progress along: tested against SQL Server
(`Fiszki.DatabaseTests/FlashcardQueryTests.cs` `DeletingAFlashcard_DeletesItsLearningProgress`,
`DeletingAUserInTheDatabase_DeletesTheirFlashcardsAndProgress`).

## Lifecycle

- Created as `Manual` by `Fiszki.Services/Services/FlashcardService.cs` `CreateAsync` from the
  Create Manual Flashcard dialog, see [[manual-flashcard-creation]]. Text and tags are cleaned
  and limited as described in [[flashcard-content-limits]].
- Created as `Ai` from accepted proposals: `Fiszki.Services/Services/GenerationService.cs`
  builds entities with `Fiszki.Services/Mapping/FlashcardMapper.cs` `ToEntity`. This page
  does not cover the generation flow itself. Only the front and back text are stored for these
  flashcards: the example and notes shown during review are dropped, tags stay empty, and
  `AiModel` and `OriginalTextHash` are left empty, so no record says which model wrote a card.
  See [[ai-flashcard-generation]].
- Updated by `FlashcardService.UpdateAsync`, which sets `UpdatedAt`. No screen calls it today:
  the edit button is a stub, see [[manual-flashcard-creation]].
- Archived (`ArchivedAt` set to now, `UpdatedAt` set too) by `FlashcardService.ArchiveAsync` when the user confirms
  "I learned it", and restored (`ArchivedAt` back to null) by `FlashcardService.RestoreAsync`; both quietly do nothing for a
  missing, foreign or already-in-state card. Archiving does not delete or change the content. The column came with change
  `add-flashcard-archiving` (2026-11-24); existing rows got null, so they stayed active. Since 2026-12-23 it is part of
  the single SQL Server migration. See
  [[flashcard-archiving]].
- Removed for good (no soft delete) by the deletion flow, see [[flashcard-deletion]]. Archiving is not a soft delete: an
  archived card is still counted and can be restored. Archived cards can be deleted too.
- Counted on the [[leaderboard]]: every row owned by an active user is one point, whatever its
  `CreationSource`, and a row with `ArchivedAt` set is worth 3 more, so creating, archiving, restoring and deleting
  flashcards moves the owner in the ranking. The newest `CreatedAt` and `ArchivedAt` of the user's rows decide ties
  (`Fiszki.Services/Services/LeaderboardService.cs` `GetAsync`).

## Related

- [[database]]
- [[flashcard-deletion]]
- [[flashcard-archiving]]
- [[flashcard-ownership]]
- [[learning-progress-entity]]
- [[leaderboard]]
