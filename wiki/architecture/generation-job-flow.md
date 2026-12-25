---
title: Generation job flow
type: architecture
summary: How an AI generation job runs: the availability check and key resolution before it starts, an in-memory job per circuit with its own cancellation, a background task that adds each streamed proposal as it arrives, polling by the page every 500 ms, final job states that nothing overwrites, failure kinds that keep the proposals that arrived, and what cancel, the end of the circuit and saving really do.
tags: [generation, job, background, polling, status, streaming, progress, cancel, cancellation, queued, generating, completed, failed, canceled, final-state, failure-kind, key-rejected, no-credits, rate-limited, answer-cut-short, break-off, in-memory, scoped, circuit, dispose, availability, logging]
sources:
  - Fiszki.Services/Services/GenerationService.cs
  - Fiszki.Services/Interfaces/IGenerationService.cs
  - Fiszki.Services/Models/Generation/GenerationStatusEnum.cs
  - Fiszki.Services/Models/Generation/GenerationStatusDto.cs
  - Fiszki.Services/Models/Generation/GenerationJobDto.cs
  - Fiszki.Services/Exceptions/GenerationException.cs
  - Fiszki.Services/Exceptions/AiAnswerCutShortException.cs
  - Fiszki.Services/DependencyInjection.cs
  - Components/Pages/GeneratePage.razor.cs
  - Components/Pages/Generate/GenerateFlashcardsViewState.cs
  - Fiszki.Tests/Services/GenerationServiceTests.cs
  - Fiszki.Services/Commands/StartGenerationCommand.cs
  - Fiszki.Services/Models/Generation/GenerationFailureKind.cs
  - Fiszki.Services/Exceptions/AiGenerationUnavailableException.cs
  - Fiszki.Services/Interfaces/IFlashcardProposalGenerator.cs
  - Fiszki.Services/Interfaces/IAiGenerationAvailability.cs
verified_commit: 4ff449cb51120d79e1fba0f028fe9959aa465f9d
confidence: high
---

# Generation job flow

## Responsibility

Starting a generation does not wait for the AI. The service creates a **job**, starts the work
in the background and returns at once; the page then reads the job's status until it ends. The
AI's answer is streamed, so the job's proposals grow while it runs and the page shows them as
they arrive. The job exists only in memory. User-facing behavior is in [[ai-flashcard-generation]];
the AI call itself is in [[openrouter-integration]]; which key is used and whether generation may
start is in [[ai-generation-availability]]. The streaming, the job's own cancellation and the final
states come from change `refresh-generate-page-with-live-progress` (archived on 2026-12-24).

## Structure

```
 GeneratePage                      GenerationService (scoped, per circuit)
 ------------                      ---------------------------------------
 StartAsync(command) ------------> validate command
                                   AI available for the user?  no -> AiGenerationUnavailableException
                                   resolve the user's key
                                   create job (Queued, own CancellationTokenSource), keep in dictionary
                                   start RunAsync on the job's token ---> Generating
        <--- job id, Queued                                               generator.StreamAsync (OpenRouter or fake)
                                                                          each proposal: added to the job (under its lock)
 every 500 ms:                                                            Completed (all proposals)
   GetStatusAsync(job id) ------>  snapshot under the job's lock          or Failed (kind, proposals that arrived)
        <--- status, proposals, requested count
 stop when the job has ended
 Cancel / leaving the page:
   CancelAsync(job id) ---------> Canceled (final), then cancel the token -> the AI's answer is closed
        <--- status after the cancel
```

- **Job store:** a `ConcurrentDictionary` field of `Fiszki.Services/Services/GenerationService.cs`
  `GenerationService`, keyed by job id. Jobs are never removed.
- **Job:** `Fiszki.Services/Services/GenerationService.cs` `GenerationJob` holds the command, its own
  `CancellationTokenSource`, an immutable list of proposals replaced under a lock as each one arrives,
  the state, the failure kind and the error. `TryStart`, `TryAdd` and `TryFinish` change it only under the
  lock; `Snapshot` returns a consistent `GenerationStatusDto`.
- **Job states** (`Fiszki.Services/Models/Generation/GenerationStatusEnum.cs`
  `GenerationStatusEnum`): `Idle` (used only by the page before anything starts), `Queued`,
  `Generating`, `Completed`, `Failed`, `Canceled`. **`Completed`, `Failed` and `Canceled` are final:**
  once one is set, no proposal is added and no other state is set.
- **Lifetime:** `IGenerationService` is registered as **scoped**
  (`Fiszki.Services/DependencyInjection.cs` `AddFiszkiServices`). In an interactive Blazor Server
  page a scoped service lives as long as the user's connection (circuit), so the jobs live and
  die with it. A reload starts again with an empty store. The service is `IDisposable`: when the
  circuit ends, `Dispose` cancels its running jobs, so no answer goes on being written and paid for.

## How the pieces behave

- **Start.** `StartAsync` validates the command (see [[ai-flashcard-generation]] for the limits)
  and throws a validation error if it is invalid; no job is created then. It then reads the user's
  AI availability (`StartGenerationCommand.UserId`) and throws
  `Fiszki.Services/Exceptions/AiGenerationUnavailableException.cs` `AiGenerationUnavailableException`
  unless the state is available or unknown, and resolves the key **before** the background task
  starts. Otherwise it returns the job id, the queue time and `Queued`. The caller's cancellation token
  is used only for these steps; the work runs on the job's own token.
- **Background work.** `Fiszki.Services/Services/GenerationService.cs` `RunAsync` sets `Generating` (only
  if the job is still `Queued`, so a cancel that came first stays), reads
  `Fiszki.Services/Interfaces/IFlashcardProposalGenerator.cs` `StreamAsync` (OpenRouter, or the fake model in
  test mode) and adds each proposal to the job as it arrives; when the stream ends normally it sets
  `Completed`. Any exception ends the job in `Fiszki.Services/Services/GenerationService.cs` `Fail`: state
  `Failed`, a `GenerationFailureKind` and a message, **keeping the proposals that arrived** (no sample card
  is ever added):

  | Exception | Failure kind | Message | Key state | Logged as |
  |---|---|---|---|---|
  | `OpenRouterAuthException` (401) | `KeyRejected` | `FailedMessage` | reported as rejected | `GenerationFailed` (Warning) |
  | `OpenRouterInsufficientCreditsException` (402) | `NoCredits` | `FailedMessage` | reported as no credits | `GenerationFailed` (Warning) |
  | `OpenRouterRateLimitException` (429) | `RateLimited` | `RateLimitedMessage` | unchanged | `GenerationFailed` (Warning) |
  | `OpenRouterForbiddenException` (403) | `Other` | `FailedMessage` | forgotten, checked again | `GenerationFailed` (Warning) |
  | `AiAnswerCutShortException` (token limit reached) | `AnswerCutShort` | `FailedMessage` | unchanged | `GenerationFailed` (Warning) |
  | anything else: an error inside the stream, a broken or stalled stream, an unreadable answer | `Other` | `FailedMessage` | unchanged | `GenerationFailedUnexpectedly` (Error) |

  `FailedMessage` is "AI generation failed. Please try again.", `RateLimitedMessage` "Too many requests to
  the AI service. Please try again in a moment.". The first four refusals come before the answer starts,
  so their jobs have no proposals; the last two rows can come after some. Until 2026-12-22 the AI call fell
  back to placeholder cards, so an AI error never reached `Failed`; until 2026-12-24 a failure dropped
  every proposal.
- **Logging.** `GenerationQueued` (job id, account id, source text length, maximum cards, key source),
  `GenerationCompleted` (proposal count and duration), `GenerationCancelled` (proposal count and duration),
  `GenerationFailed` at Warning and `GenerationFailedUnexpectedly` at Error with the exception, both with the
  number of proposals that arrived, `GenerationRefused` for an invalid command or AI unavailable (with the
  state) and `ProposalsSaved`. Status reads and single arriving proposals are not logged
  (`Fiszki.Services/Services/GenerationService.cs` `Log`; see [[application-logging]]).
- **Status.** `GetStatusAsync` returns a snapshot: the state, the number of proposals, the proposals that
  arrived so far (for every state), the error text, the failure kind and the requested count
  (`Fiszki.Services/Models/Generation/GenerationStatusDto.cs` `RequestedCount`). An unknown job id throws
  `GenerationException` with "Generation job {id} not found".
- **Polling in the page.** `Components/Pages/GeneratePage.razor.cs` `PollGenerationStatus` reads the status
  every 500 ms (`PollIntervalMs`) while the job is queued or generating, renders after each read, and
  merges the proposals by id (`Components/Pages/Generate/GenerateFlashcardsViewState.cs` `MergeProposals`).
  `ShowFailureAsync` turns a `KeyRejected` or `NoCredits` job into the "AI generation is not available"
  notice, a failure with proposals into the break-off warning, and any other into the job's error with
  Try Again.
- **Cancel.** `Fiszki.Services/Services/GenerationService.cs` `CancelAsync` (through `CancelJob`) sets
  `Canceled` under the job's lock and logs `GenerationCancelled`, then cancels the job's token, which closes
  the AI's answer (OpenRouter then stops the model and its billing), and returns the status after the
  cancel, so the page shows exactly the proposals the job kept. The `OperationCanceledException` this causes
  in `RunAsync` ends the work without changing the state; whatever the generator does afterwards, the job
  stays `Canceled`. An unknown id returns null. The page calls it from its Cancel button, when the user
  confirms leaving during a generation, and from its `Dispose`. Until 2026-12-24 the page never called it and
  a cancel was overwritten when the AI call ended.
- **Saving is separate from the job.** `SaveProposalsAsync` takes the proposals sent by the page,
  not the ones in the job store. The proposal id is reused as the id of the saved flashcard
  (`Fiszki.Services/Mapping/FlashcardMapper.cs` `ToEntity`), so saving the same proposal twice
  would hit a duplicate key (inferred, not tested).

## Interactions

- Calls: [[ai-generation-availability]] for the state and the key, [[openrouter-integration]] for the
  streamed AI request (through the generator).
- Called by: `Components/Pages/GeneratePage.razor.cs` through `IGenerationService`.
- Writes to the database only in `SaveProposalsAsync`, see [[flashcard-entity]].

## Tests

`Fiszki.Tests/Services/GenerationServiceTests.cs` covers: a started job returns an id with a queued
status, invalid command throws, the refusal without an available key (nothing runs), the key resolved for
the user, every row of the failure table (`FailedGeneration_FailsTheJobWithItsKind_AndNoProposals`) and the
refusals reported to the key states, status of an existing and an unknown job; with a generator driven step
by step: proposals visible while generating and in order
(`Proposals_AreVisible_WhileTheJobGenerates_InTheirOrder`), fewer cards than requested, a failure part way
and an answer cut short keeping their proposals, Cancel cancelling the generator's token and returning the
kept proposals (`Cancel_StopsTheGenerator_AndReturnsTheProposalsItKept`), a canceled job staying canceled
whatever the generator does next, disposing the service cancelling its jobs
(`DisposingTheService_CancelsItsRunningGenerations`), cancel of an unknown job, and the log events with their
proposal counts. It does not cover job cleanup (jobs are never removed).

## Related

- [[ai-flashcard-generation]]
- [[ai-generation-availability]]
- [[openrouter-integration]]
- [[application-logging]]
- [[application-layers]]
