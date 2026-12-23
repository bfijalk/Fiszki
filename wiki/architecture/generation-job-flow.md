---
title: Generation job flow
type: architecture
summary: How an AI generation job runs: the availability check and key resolution before it starts, an in-memory job per service instance, a background task with the OpenRouter or fake generator, polling by the page every 1.5 seconds, the job states and failure kinds, and what cancel, failure and saving really do.
tags: [generation, job, background, polling, status, cancel, queued, generating, completed, failed, failure-kind, key-rejected, no-credits, rate-limited, in-memory, scoped, circuit, availability, logging]
sources:
  - Fiszki.Services/Services/GenerationService.cs
  - Fiszki.Services/Interfaces/IGenerationService.cs
  - Fiszki.Services/Models/Generation/GenerationStatusEnum.cs
  - Fiszki.Services/Models/Generation/GenerationStatusDto.cs
  - Fiszki.Services/Models/Generation/GenerationJobDto.cs
  - Fiszki.Services/Exceptions/GenerationException.cs
  - Fiszki.Services/DependencyInjection.cs
  - Components/Pages/GeneratePage.razor.cs
  - Fiszki.Tests/Services/GenerationServiceTests.cs
  - Fiszki.Services/Commands/StartGenerationCommand.cs
  - Fiszki.Services/Models/Generation/GenerationFailureKind.cs
  - Fiszki.Services/Exceptions/AiGenerationUnavailableException.cs
  - Fiszki.Services/Interfaces/IFlashcardProposalGenerator.cs
  - Fiszki.Services/Interfaces/IAiGenerationAvailability.cs
verified_commit: 093e88ab30eeef6948c48d9d461eac98b16e2019
confidence: high
---

# Generation job flow

## Responsibility

Starting a generation does not wait for the AI. The service creates a **job**, starts the work
in the background and returns at once; the page then asks for the job's status until it is done.
The job exists only in memory. User-facing behavior is in [[ai-flashcard-generation]]; the AI call
itself is in [[openrouter-integration]]; which key is used and whether generation may start is in
[[ai-generation-availability]].

## Structure

```
 GeneratePage                      GenerationService (scoped)
 ------------                      --------------------------
 StartAsync(command) ------------> validate command
                                   AI available for the user?  no -> AiGenerationUnavailableException
                                   resolve the user's key
                                   create job (Queued), keep in in-memory dictionary
                                   start background task ------> Generating
        <--- job id, Queued                                       generator (OpenRouter or fake)
                                                                  Completed (proposals)
 loop every 1.5 s:                                                or Failed (failure kind, no proposals)
   GetStatusAsync(job id) ------>  read job from the dictionary
        <--- status, proposals
 stop when Completed or Failed
```

- **Job store:** a `ConcurrentDictionary` field of `Fiszki.Services/Services/GenerationService.cs`
  `GenerationService`, keyed by job id. Jobs are never removed.
- **Job states** (`Fiszki.Services/Models/Generation/GenerationStatusEnum.cs`
  `GenerationStatusEnum`): `Idle` (used only by the page before anything starts), `Queued`,
  `Generating`, `Completed`, `Failed`, `Canceled`.
- **Lifetime:** `IGenerationService` is registered as **scoped**
  (`Fiszki.Services/DependencyInjection.cs` `AddFiszkiServices`). In an interactive Blazor Server
  page a scoped service lives as long as the user's connection (circuit), so the jobs live and
  die with it. A reload starts again with an empty store.

## How the pieces behave

- **Start.** `StartAsync` validates the command (see [[ai-flashcard-generation]] for the limits)
  and throws a validation error if it is invalid; no job is created then. It then reads the user's
  AI availability (`StartGenerationCommand.UserId`) and throws
  `Fiszki.Services/Exceptions/AiGenerationUnavailableException.cs` `AiGenerationUnavailableException`
  unless the state is available or unknown, and resolves the key **before** the background task
  starts. Otherwise it returns the job id, the queue time and `Queued`.
- **Background work.** The task sets `Generating` (only if the job is still `Queued`, so a cancel that came
  first is not overwritten; fixed on 2026-12-23 in change `add-application-logging`), asks the generator
  (`Fiszki.Services/Interfaces/IFlashcardProposalGenerator.cs`: OpenRouter, or the fake model in test
  mode) with the resolved key, stores the proposals and sets `Completed`. Any exception ends the job in
  `Fiszki.Services/Services/GenerationService.cs` `Fail`: no proposals, state `Failed`, a
  `GenerationFailureKind` and a message:

  | Exception | Failure kind | Message | Key state |
  |---|---|---|---|
  | `OpenRouterAuthException` (401) | `KeyRejected` | `FailedMessage` | reported as rejected |
  | `OpenRouterInsufficientCreditsException` (402) | `NoCredits` | `FailedMessage` | reported as no credits |
  | `OpenRouterRateLimitException` (429) | `RateLimited` | `RateLimitedMessage` | unchanged |
  | `OpenRouterForbiddenException` (403) | `Other` | `FailedMessage` | forgotten, checked again |
  | anything else | `Other` | `FailedMessage` | unchanged |

  `FailedMessage` is "AI generation failed. Please try again.", `RateLimitedMessage` "Too many requests to
  the AI service. Please try again in a moment.". Until 2026-12-22 the AI call fell back to placeholder
  cards, so an AI error never reached `Failed`.
- **Logging.** `GenerationQueued` (job id, account id, source text length, maximum cards, key source),
  `GenerationCompleted` (proposal count and duration), `GenerationFailed` at Warning for the four OpenRouter
  refusals (401, 402, 403, 429; no stack trace), `GenerationFailedUnexpectedly` at Error with the exception for
  anything else, `GenerationRefused` for an invalid command or AI unavailable (with the state),
  `GenerationCancelled` and `ProposalsSaved`. Status polling is not logged (`Fiszki.Services/Services/GenerationService.cs`
  `Log`; see [[application-logging]]).
- **Status.** `GetStatusAsync` returns the state, the number of proposals, the proposals, the
  error text and the failure kind. An unknown job id throws `GenerationException` with "Generation job
  {id} not found".
- **Polling in the page.** `Components/Pages/GeneratePage.razor.cs` `PollGenerationStatus` waits
  1.5 seconds between calls and stops on `Completed` or `Failed`. It copies the proposals into the
  page state. On `Failed` it calls `ShowFailureAsync`: a `KeyRejected` or `NoCredits` job re-reads the
  availability and shows the "AI generation is not available" notice; any other shows the job's error
  with Try Again.
- **Cancel.** `CancelAsync` sets the job to `Canceled` (an unknown id is ignored) and logs
  `GenerationCancelled`. It does not stop the background task: a cancel before the task starts is kept while
  it runs, but the task sets `Completed` or `Failed` when it ends, which replaces `Canceled`. The page does not call `CancelAsync` at all: its cancel button only stops polling.
- **Saving is separate from the job.** `SaveProposalsAsync` takes the proposals sent by the page,
  not the ones in the job store. The proposal id is reused as the id of the saved flashcard
  (`Fiszki.Services/Mapping/FlashcardMapper.cs` `ToEntity`), so saving the same proposal twice
  would hit a duplicate key (inferred, not tested).

## Interactions

- Calls: [[ai-generation-availability]] for the state and the key, [[openrouter-integration]] for the
  AI request (through the generator).
- Called by: `Components/Pages/GeneratePage.razor.cs` through `IGenerationService`.
- Writes to the database only in `SaveProposalsAsync`, see [[flashcard-entity]].

## Tests

`Fiszki.Tests/Services/GenerationServiceTests.cs` covers: a started job returns an id with a
queued status, invalid command throws, the refusal without an available key (nothing runs), the key
resolved for the user, every row of the failure table (`FailedGeneration_FailsTheJobWithItsKind_AndNoProposals`)
and the refusals reported to the key states, status of an existing and an unknown job, cancel of an
existing job (the status is `Canceled` while the generator has not finished) and of an unknown job. It
does not cover the background task finishing after a cancel, polling, or job cleanup.

## Related

- [[ai-flashcard-generation]]
- [[ai-generation-availability]]
- [[openrouter-integration]]
- [[application-layers]]
