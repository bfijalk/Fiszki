# Design

## Context

See proposal.md for why. The current state that shapes the approach:

- **Generation jobs.** `GenerationService` is scoped (it lives as long as the user's Blazor circuit) and keeps jobs
  in a `ConcurrentDictionary`. `StartAsync` starts a `Task.Run` that uses the caller's cancellation token (the
  page passes none), awaits `IFlashcardProposalGenerator.GenerateAsync` for the whole list and then sets
  `Completed`; any exception sets `Failed` with no proposals. `CancelAsync` only sets `Canceled`, and the task
  overwrites it when it ends; a cancelled token ends the job as `Failed`. `GenerationStatusDto` already has
  `ProposalsGenerated`, which stays 0 until the end.
- **The page.** `GeneratePage` polls `GetStatusAsync` every 1.5 seconds and replaces its view models from the
  DTOs on every poll. Its Cancel and its `Dispose` only stop the polling. `LoadingOverlay`, `EmptyState`,
  `ErrorState`, `ProposalsSection` and `UnsavedChangesDialog` use MudBlazor; `SourceInputForm` and
  `ProposalReviewDialog` use Bootstrap. A navigation guard is commented out and `HasUnsavedEdits` is unused. The
  save result is a MudBlazor message box.
- **OpenRouter client.** `OpenRouterChatService.CompleteAsync` sends one request and reads the whole body. The
  typed `HttpClient` has `Timeout = RequestTimeout` and no resilience handler. `ChatStreamChunk`,
  `OpenRouterOptions.EnableStreaming` and `WithStreaming()` exist but nothing reads a stream. Error bodies and
  answers are never logged, only status codes, error codes and reading positions (archived `add-log-export`, D7).
- **The generator.** `OpenRouterFlashcardProposalGenerator` asks `openai/gpt-4o-mini` for a `json_schema`
  answer `{"flashcards":[{"front","back","example"}]}` with `maxItems = MaxCards` and a fixed `max_tokens` of 2000.
  The fake generator of test mode returns all cards at once.
- **OpenRouter streaming facts** (OpenRouter's streaming reference, checked 2026-12-23): events are `data:` lines
  with JSON chunks, comment lines such as `: OPENROUTER PROCESSING` may appear and can be ignored, and the stream
  ends with `data: [DONE]`. Errors before the response starts keep their HTTP status (401, 402, 429, 5xx). Once
  streaming started the status stays 200 and an error arrives as a chunk with a top-level `error` and a choice with
  `finish_reason: "error"`; hitting the token limit ends with `finish_reason: "length"`. The last chunk before
  `[DONE]` carries `usage`. Aborting the connection stops processing and billing for supported providers, OpenAI
  among them.
- **.NET.** With `HttpCompletionOption.ResponseHeadersRead`, `HttpClient.Timeout` covers the request only until
  the response headers arrive, not the reading of the body. `NavigationLock` (since .NET 7) can intercept
  navigation inside the app (`OnBeforeInternalNavigation`, awaiting a decision and calling `PreventNavigation`)
  and ask the browser to confirm leaving (`ConfirmExternalNavigation`).
- **Logout.** The menu's Logout calls `MarkUserAsLoggedOut()`, which notifies the authentication state at once,
  and only then navigates to `/`. The protected Generate page would be torn down before any navigation guard ran.
  The `/logout` page already does the same two steps.
- **Tests.** The Gherkin scenarios rely on "Generation completed", "Generated Flashcards (X of Y selected)",
  "Accept All", "Save Selected" and the `data-testid` values of the form and the list; one waiting selector in
  `FlashcardGenerationPage` is `.mud-paper:has-text('Example:')`. Locally they run on the fake model; in CI, on
  pull requests, against OpenRouter. Each scenario gets a fresh browser context.
- **Constraints from specs and architecture.** No user content in logs; routine reads (status polling) not above
  Debug; stable log event names; `Fiszki.Services` must not depend on ASP.NET Core; About Technicalities claims
  "In-memory generation jobs with progress polling".

## Goals / Non-Goals

**Goals:**
- Progress counted from the AI's own output, never estimated.
- Cancel that stops the paid work, and terminal job states that nothing overwrites.
- No race between the page and the job: what the page shows after Cancel is exactly what the job kept.
- A Generate page built from the same Bootstrap parts as the other pages.

**Non-Goals:**
- Pushing status to the page instead of polling.
- Resuming or retrying a broken stream.
- Changing the prompt, the model or the role of the selected language.
- Removing MudBlazor from the application (other pages still use it).
- Keeping proposals across a reload, sharing jobs between circuits, removing old jobs from memory.

## Decisions

### D1. A streamed completion in the OpenRouter client

`IOpenRouterChatService` gains `StreamAsync(session, options, ct)` returning `IAsyncEnumerable<ChatStreamChunk>`
(content delta, finish reason, usage when present). It sends `stream: true`, uses `ResponseHeadersRead`, and
passes a non-success status to the existing `HandleErrorResponseAsync`, so 401, 402, 403 and 429 keep their typed
exceptions. It then reads the body line by line: blank and `:` lines are skipped, `data: [DONE]` ends the stream,
every other `data:` line is one chunk. A chunk with a top-level `error` throws `OpenRouterStreamException` carrying
only OpenRouter's error code (the message is never read, as in `ReadErrorCode`). When the stream ends, the client
logs `OpenRouterCompletionCompleted` with the usage of the last chunk; a cancelled stream logs the existing
`OpenRouterCallCancelled`.

Reading has its own **idle timeout** (`OpenRouterOptions.StreamIdleTimeout`, default 30 seconds): a linked token
is restarted after every `data:` line. Comment lines do not restart it, so a provider that only sends keep-alives
still times out. `RequestTimeout` keeps bounding the time until the headers arrive.

The non-streaming `CompleteAsync` and `CompleteStructuredAsync` stay (their tests and the key check do not
change); the generator stops using them. The unused `EnableStreaming` option is removed.

*Alternatives:* `SseParser` from the `System.Net.ServerSentEvents` package: correct, but a package for a format
this small (data lines, comments, an end marker) is not needed. The OpenAI .NET SDK: a second client with its own
error model and logging, against the existing conventions.

### D2. Complete flashcards are cut out of the partial JSON

A `FlashcardStreamParser` in `Services/AiGeneration` receives the content deltas, appends their UTF-8 bytes to a
buffer and runs a `Utf8JsonReader` with `isFinalBlock: false` and the `JsonReaderState` kept from the previous
call, from the last consumed position. It tracks the depth; an object that starts inside the `flashcards` array
is remembered by its offset, and at its matching end the slice is deserialized into `GeneratedFlashcard` and
returned. Consumed bytes are dropped. A token cut at the end of the buffer simply waits for more bytes.

A card without a front, a back or an example, or JSON that is still incomplete when the stream ends normally,
makes the answer unreadable (`OpenRouterSchemaValidationException`, logged only with the reading position). Cards
beyond `MaxCards` are ignored.

*Alternatives:* re-parsing the whole text with a tolerant parser after every delta (quadratic, and a tolerant
parser is another dependency); a hand-written brace counter (escapes and multi-byte characters are exactly what
`Utf8JsonReader` already gets right).

### D3. The generator yields proposals one at a time

`IFlashcardProposalGenerator` becomes `StreamAsync(command, apiKey, ct)` returning
`IAsyncEnumerable<FlashcardProposalDto>`. The OpenRouter generator keeps its prompt and schema, streams the
completion, feeds the parser and yields each card. When the stream ends with `finish_reason: "length"` it throws
`AiAnswerCutShortException` after the cards it yielded.

`max_tokens` is computed from the card count (a fixed allowance for the JSON envelope plus an allowance per card,
tuned once on a real 50-card answer) instead of the fixed 2000.

The fake generator yields its cards with `Task.Delay(pause, ct)` between them. The pause is a setting next to the
fake-model setting, default 150 ms; it honors cancellation, so Cancel works offline too.

### D4. Jobs own their cancellation and their states are final

`GenerationJob` gets its own `CancellationTokenSource`, the requested count, a lock, and an immutable list of
proposals that is replaced under the lock when a card arrives, so a status read always gets a consistent snapshot.
The background task uses the job's token, never the caller's.

```
            start task                 first card / more cards
 Queued ---------------> Generating ---------------------------+
   |                       |   |   |                           |
   |                       |   |   +-- stream ends normally --> Completed (all proposals)
   |                       |   +------ exception -------------> Failed (proposals that arrived, kind, error)
   +--- CancelAsync -------+---------- CancelAsync -----------> Canceled (proposals that arrived)

 Completed, Failed and Canceled are final: under the job's lock no proposal is added and no state is set after them.
```

`CancelAsync` sets `Canceled` under the lock, then cancels the token (which closes the HTTP stream) and returns the
status snapshot (`Task<GenerationStatusDto>`), so the page shows exactly the kept proposals. The task treats the
resulting `OperationCanceledException` as the end of a cancelled job, not as a failure. `GenerationStatusDto` gets
`RequestedCount` and always carries the proposals that arrived, also for `Failed`. `GenerationFailureKind` gets
`AnswerCutShort`. `GenerationService` implements `IDisposable` and cancels its running jobs, so a stream stops when
the circuit ends.

*Alternative:* a callback or event from the service to the page instead of polling (see Non-Goals): smoother, but
it changes the contract and the About Technicalities claim, and the poll is a dictionary read.

### D5. The page polls faster and merges by id

While a job is `Queued` or `Generating`, the page polls every 500 ms. It merges the proposals by id: new ones are
appended as new view models, existing ones are kept, and the list renders with `@key`. The page derives:

- stage: "waiting for the AI's answer" while no proposal arrived, "writing flashcards" after that;
- "Writing flashcard N of M" with `N = min(arrived + 1, M)`, a progress bar of `arrived / M`;
- elapsed time from a stopwatch started on submit;
- the end state from the final status: completed (with the requested count when fewer arrived), canceled, broke
  off (`Failed` with proposals: the warning of the spec), or the existing error (`Failed` without proposals).

Checkboxes, "Accept All", Edit and "Save Selected" are disabled while the job runs. The view model keeps one
selection flag; `ToDto` sends a selected proposal as accepted and an unselected one as not accepted, so
`SaveProposalsCommand` and its validator stay as they are. Rejection disappears from the page.

### D6. Page structure in Bootstrap

```
 GeneratePage
 +-- header: h2.text-primary + bi-stars, muted subtitle, hr        (as Flashcards, Account)
 +-- availability states                                           (texts unchanged)
 +-- SourceInputForm        card; "N / 5000 characters" counter
 +-- GenerationProgress     card; stage steps, "Writing flashcard N of M", progress bar, elapsed time, Cancel
 +-- GenerationOutcome      alerts: completed, canceled, broke off + Try Again, save result + link to Flashcards
 +-- ErrorState             error + Try Again + Create flashcard manually   (Bootstrap)
 +-- EmptyState             before the first generation                     (Bootstrap)
 +-- ProposalsSection       sticky action bar: header (X of Y selected), Accept All, Save Selected (X)
 |   +-- ProposalCard       grid card like on Flashcards: checkbox, AI badge, question, answer, example, Edit
 +-- ProposalReviewDialog   Bootstrap modal markup, like the delete confirmation on Flashcards
 +-- ConfirmLossDialog      the single confirmation dialog (D7)
 +-- NavigationLock         only while there is work to lose (D7)
```

`LoadingOverlay` and `UnsavedChangesDialog` are deleted; no Generate component uses MudBlazor, and the page no
longer injects `IDialogService`. New styles go into the components' isolated CSS (`.razor.css`). Every
`data-testid` the tests or specs use is kept on the equivalent element; new elements get their own
(`generation-progress`, `generation-progress-count`, `proposal-checkbox`, `generation-outcome`,
`confirm-loss-dialog`, `confirm-loss-message`, `confirm-loss-stay`, `confirm-loss-confirm`).

Each outcome message is one element, so a test can find "Generation completed" or "Generation canceled" whole.
The link after a save reads "View your collection": the browser tests find menu entries by their accessible name,
which Playwright matches as a substring, and a link named "Go to your flashcards" also matched the menu's
"Flashcards". The dialog's close button is labelled "Close" for the same reason: labelled "Stay", it matched the
"Stay" button too.

### D7. One confirmation dialog for every way of losing work

`HasWorkToLose` is true while a job runs or while any proposal is selected. The page renders
`<NavigationLock OnBeforeInternalNavigation="ConfirmLeaveAsync" ConfirmExternalNavigation="true" />` **only while
`HasWorkToLose` is true or a confirmation is open**. A lock that is always rendered registers a location-changing
handler, so every navigation from the page takes an extra round trip to the server even with nothing to lose; that
was enough to break the browser test that follows the double navigation of "Create flashcard manually"
(`/flashcards?create=manual`, then `/flashcards`). Rendered only when needed, the lock leaves any other navigation
exactly as on the other pages, and adding or removing it also switches the browser's own confirmation on and off.

`ConfirmLeaveAsync` opens `ConfirmLossDialog` and awaits a `TaskCompletionSource<bool>`. "Stay" calls
`PreventNavigation()`; "Leave page" cancels a running job through `CancelAsync` and lets the navigation continue.
"Generate Flashcards" and "Try Again" use the same dialog with the action "Discard". A newer question closes an open
one as "Stay".

The text comes from one pure function of the situation (running with N of M arrived, or N selected), the action
(leave or discard) and the singular or plural, unit-tested against the strings of the spec. The open dialog keeps
only the action and computes its text from the current state at every render, so the count of a running generation
goes on while the user decides. If the generation ends while the dialog is open and no proposal is selected, there
is nothing left to lose: the poll resolves the dialog as confirmed and the action the user asked for goes on, as the
spec allows no dialog without work to lose.

The menu's Logout navigates to `/logout` instead of logging out first, so the lock runs before the user is logged
out; what the user sees after logging out does not change. A page lives until the next page has rendered, and the
Logout page navigates on to Home at once, while the Generate page's lock is still registered and its proposals still
selected: without care the lock would ask a second time and, when the page goes away, answer "Stay", leaving the
user logged out on a blank `/logout`. So once the user confirms leaving, the page remembers it (`_leaving`) and lets
every further navigation pass. For a reload, closing the tab or another website the browser shows its own dialog,
whose text cannot be set; Playwright sees it as a `beforeunload` dialog event, which the browser test uses. If the
page is disposed with a job still running (for example when the circuit ends), `Dispose` calls `CancelAsync`.

*Alternatives:* JavaScript `confirm()` (unstyled, blocks the browser, different from the other dialogs); a
MudBlazor dialog (the page leaves MudBlazor); a lock rendered all the time (see above).

### D8. Logging

- `GenerationCancelled` (4006) gets the number of proposals that arrived and the duration; `GenerationFailed`
  (Warning, now also for `AnswerCutShort`) and `GenerationFailedUnexpectedly` (Error) get the number of proposals
  that arrived. Names and ids stay the same.
- A stream error inside a 200 response is logged at Warning with OpenRouter's error code only, as a new event in
  the OpenRouter range with a stable name.
- Single arriving cards and stream chunks are not logged above Debug, and their text never. Parser failures log
  only the reading position.

### D9. Tests

- **Unit:** the stream reader against a stubbed handler that streams its body (comments, `[DONE]`, a usage chunk,
  an error chunk with 200, a stalled stream hitting the idle timeout, cancellation closing the response); the
  parser fed one valid answer cut at every byte position, with escapes and Polish letters; the generator's token
  limit and `AnswerCutShort`; the service: proposals visible while streaming, Cancel final and returning the kept
  proposals, nothing added after Cancel, a failure part way keeping proposals, a failure before the first card
  keeping none, `Dispose` cancelling; the confirmation texts.
- **Gherkin**, on the fake model locally and OpenRouter in CI: the progress count before "Generation completed";
  selecting one card; Cancel after "Writing flashcard 3 of 20" keeping a stable number of cards (at least 2); the
  dialog with Stay and Leave page; no dialog with nothing selected; Logout with selected cards and Stay. The page
  object's `.mud-paper` selector becomes a `data-testid` selector. The existing scenarios stay valid.

## Risks / Trade-offs

- [Stream errors may differ from the documented shape] → any `error` field or `finish_reason: "error"` ends the
  stream as broken off; the message is never read; covered by unit tests with the documented shape.
- [The Cancel scenario is timing-dependent on the real model in CI] → it waits for "Writing flashcard 3 of 20",
  then checks that the count stays the same, never an exact number; 20 cards leave a window of seconds.
- [Polling every 500 ms] → a dictionary read per open, generating page, not logged above Debug, only while a job
  runs.
- [A larger token limit allows larger answers] → bounded by 50 cards; the user sees the count and can cancel, and
  cancelling stops billing for the providers of this model.
- [OpenRouter could route a request to a provider without stream cancellation] → billing then runs to the end of
  that answer, as it does for every request today.
- [Driving the browser's own leave dialog from Playwright] → use the `beforeunload` dialog event with a page close
  that runs unload handlers; if that is not reliable, the reload scenario is checked by hand and noted in the
  tasks.
- [Users miss Reject and Undo] → an unselected card is not saved and the header counts the selection.

## Migration Plan

No data or schema change. The new settings (`StreamIdleTimeout`, the fake model's pause) have defaults, so no
deployment step is needed. Rollback is a redeploy of the previous version; jobs live in memory and disappear with
it.
