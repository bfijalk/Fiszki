---
title: Learning progress entity
type: data-model
summary: The learning_progress table and LearningProgress entity that hold spaced-repetition state per flashcard, and how it is deleted with its flashcard.
tags: [client-cascade, learning-progress, spaced-repetition, entity, table, database, review, cascade, ease-factor, unrelated-to-archive]
sources:
  - Fiszki.Database/Entities/LearningProgress.cs
  - Fiszki.Database/Configurations/LearningProgressConfiguration.cs
  - Fiszki.Database/Migrations/20261223132210_InitialCreate.cs
  - Fiszki.DatabaseTests/FlashcardQueryTests.cs
  - Fiszki.Services/Services/TestDataSeeder.cs
verified_commit: 859cc487957c2cc27606ce0b341d90bef811a48e
confidence: high
---

# Learning progress entity

## Entity

One record per flashcard holding its review schedule for spaced repetition. Stored in the
`learning_progress` table and mapped from
`Fiszki.Database/Entities/LearningProgress.cs` `LearningProgress`.

## Fields

| Field | Type | Constraints | Meaning |
|---|---|---|---|
| `Id` | GUID | primary key | Record identifier |
| `FlashcardId` | GUID | **unique** | The flashcard this record belongs to |
| `UserId` | GUID | indexed together with `NextReviewDate` | Owner |
| `EaseFactor` | double | default 2.5 | Spaced-repetition ease factor |
| `Interval` | int | | Current review interval |
| `Repetitions` | int | | Number of successful repetitions |
| `NextReviewDate` | `datetime2` | default now (UTC) | When the flashcard is due |
| `LastReviewDate` | `datetime2`, nullable | | Last review time |
| `CreatedAt` / `UpdatedAt` | `datetime2` | UTC, read back as UTC | Bookkeeping |

## Relations

- **Flashcard:** one-to-one, `FlashcardId` is unique. Deleting the flashcard deletes this
  record (`DeleteBehavior.Cascade`).
  (`Fiszki.Database/Configurations/LearningProgressConfiguration.cs` `Configure`)
- **User:** many records to one user. Deleting the user deletes their records. The foreign key to `users` is
  `DeleteBehavior.ClientCascade`: SQL Server refuses two cascade paths to one table, so the database cascades only
  through the flashcard, and EF deletes tracked records directly
  (`Fiszki.Database/Configurations/LearningProgressConfiguration.cs` `Configure`; see [[database]]). A user
  deleted in the database still loses their records, through their flashcards
  (`Fiszki.DatabaseTests/FlashcardQueryTests.cs` `DeletingAUserInTheDatabase_DeletesTheirFlashcardsAndProgress`).

## Lifecycle

**Not the "learning progress" percentage.** The learning progress shown on the Flashcards page and the leaderboard is the
share of archived ("learned") flashcards and is computed from `ArchivedAt` on the flashcard, see [[flashcard-archiving]]. This
table is not read or written for it.

In the current code no application flow creates or updates learning-progress records. The
only code that creates them is the test data seeder
(`Fiszki.Services/Services/TestDataSeeder.cs` `TestDataSeeder`). The table and mapping are in
place, so the cascade rule is structural today: it matters for seeded data and for when a
review feature writes these records.

## Related

- [[database]]
- [[flashcard-entity]]
- [[flashcard-deletion]]
- [[flashcard-archiving]]
