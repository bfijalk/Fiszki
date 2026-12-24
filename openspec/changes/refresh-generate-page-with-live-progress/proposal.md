# Proposal

## Why

While flashcards are being generated, the Generate page shows only a dark full-screen overlay with a spinner:
the user cannot tell whether anything is happening or how far it got, because the AI answers in one piece and
the service learns the number of cards only at the very end. "Cancel Generation" does not cancel anything: it
stops the page from waiting while the AI call runs on and is paid for. The page also looks unlike the rest of
the application: it mixes MudBlazor (Material) components with the Bootstrap look of the Flashcards, Account
and Leaderboard pages, and proposals can only be accepted all at once.

## What Changes

- **Live progress.** The AI's answer is streamed from OpenRouter and every flashcard is taken as soon as it is
  complete. The page shows the stage (text sent, AI is writing, ready) and "Writing flashcard N of M", with a
  progress bar and the elapsed time, in a panel on the page instead of the full-screen overlay. Flashcards
  appear in the list as they arrive and can be reviewed once the generation has ended.
- **Cancel really cancels.** Cancel stops the AI call, and the job ends as canceled instead of being
  overwritten by a later completion or failure. Leaving the page while a generation runs (after confirming)
  cancels it too.
- **Cards that arrived are kept.** After Cancel, or when the answer breaks off part way (a network error, a
  timeout, an answer cut short), the flashcards that already arrived stay on the page and can be saved. A
  break-off shows a warning with "Try Again". A failure before the first flashcard is shown as today, without
  proposals.
- **BREAKING (behavior):** the spec rule "no proposals are shown" for a failed generation now applies only
  to a failure before the first flashcard arrived.
- **Selecting cards.** Every proposal has a checkbox; nothing is selected at first; "Accept All" selects every
  proposal. The per-card Reject (X) and Undo buttons and "Reject All" are removed: a proposal that is not
  selected is not saved. Edit stays, and saving an edit selects the card.
- **Warning before unsaved work is lost.** When a generation is running or selected flashcards are not saved,
  leaving the page within the application (including Logout), starting a new generation or "Try Again" asks
  for confirmation in one dialog whose text depends on the situation. Reloading or closing the browser tab
  shows the browser's own confirmation instead.
- **Fewer cards than asked for is not an error.** The completed state says how many flashcards arrived.
- **Consistent look.** The whole page uses Bootstrap like the other pages: a page header with an icon and a
  subtitle, a card for the source text with a character counter, the progress panel, proposals shown as
  flashcard cards like on the Flashcards page, an inline confirmation after saving instead of a message box.
- **Larger answers fit.** The answer's token limit grows with the number of requested cards instead of being
  fixed, so a large request is not cut short by the limit.
- **Fake model in test mode** returns its cards one at a time with a short pause, so the progress and Cancel can
  be seen and tested locally.
- Unchanged: the input limits, the language and card-count fields, the AI availability notice, what is saved,
  status polling by the page. Out of scope: the selected language not affecting the prompt (a separate change),
  pushing status to the page instead of polling.

## Capabilities

### New Capabilities
- `ai-flashcard-generation`: the Generate page's generation and review: the source form, the live progress
  with the stage and the flashcard count, Cancel and what it keeps, selecting proposals with checkboxes and
  "Accept All", saving the selected proposals, and the warning before leaving with unsaved work.

### Modified Capabilities
- `ai-generation-availability`: "Failed generation shows an error" keeps the flashcards that arrived before a
  failure part way; "Fake AI model in test mode" returns its cards one at a time.
- `observability`: "AI generation is logged" also logs a cancelled generation and a generation that broke off
  with the number of flashcards that arrived; a new requirement keeps the single streamed flashcards out of the
  logs above Debug and their text out of the logs entirely.

## Impact

- **Services (`Fiszki.Services`):** the OpenRouter client gains a streamed chat completion (server-sent events,
  errors that arrive inside the stream, token usage from the last event, an idle timeout while reading);
  `IFlashcardProposalGenerator` returns proposals one at a time; the OpenRouter generator parses complete
  flashcards out of the partial JSON answer and sizes the token limit by the card count; the fake generator
  streams with a pause; `GenerationService` gives each job its own cancellation, adds proposals as they arrive,
  keeps them on cancel and on a failure part way, and `CancelAsync` stops the work; `GenerationStatusDto`
  carries the requested count and whether the job stopped part way.
- **Website:** the Generate page and its components (`Components/Pages/Generate/`) are rebuilt with Bootstrap;
  `LoadingOverlay`, `EmptyState`, `ErrorState`, `ProposalsSection` and `UnsavedChangesDialog` stop using
  MudBlazor; a progress panel and a leave dialog are added; the page uses `NavigationLock`; the menu's Logout
  goes through the existing `/logout` page so that the warning can intercept it. Status polling becomes faster.
- **Configuration:** an idle timeout for streamed answers in the OpenRouter options, with a default; the fake
  model's pause, with a default.
- **Tests:** unit tests for the stream reader, the partial-JSON parser, cancellation and partial results;
  Gherkin scenarios for the progress, Cancel keeping cards, selecting a single card and the leave warning, on
  the fake model locally and on OpenRouter in CI; the page object's MudBlazor selector is replaced.
- **Pages and docs:** the About Technicalities claim "In-memory generation jobs with progress polling" stays
  true. Wiki pages are refreshed by the wiki ingest when the change is archived.
