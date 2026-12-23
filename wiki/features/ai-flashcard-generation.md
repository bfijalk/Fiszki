---
title: AI flashcard generation
type: feature
summary: How a logged-in user generates flashcard proposals with AI on the Generate page, reviews, edits and rejects them, and saves the accepted ones as flashcards; limits, states, the notice when AI generation is not available, the error shown when a generation fails (no placeholder cards) and what is not saved.
tags: [generation, generate, ai, proposals, flashcards, openrouter, source-text, language, max-cards, accept-all, reject, save-selected, review, edit, availability, unavailable, error, try-again, failure, no-placeholder, fake-model, token-usage, logging]
sources:
  - Fiszki.FunctionalTests/Features/FlashcardGeneration.feature
  - Components/Pages/GeneratePage.razor
  - Components/Pages/GeneratePage.razor.cs
  - Components/Pages/Generate/SourceInputForm.razor
  - Components/Pages/Generate/SourceInputForm.razor.cs
  - Components/Pages/Generate/ProposalsSection.razor
  - Components/Pages/Generate/ProposalsSection.razor.cs
  - Components/Pages/Generate/ProposalReviewDialog.razor
  - Components/Pages/Generate/FlashcardProposalViewModel.cs
  - Components/Pages/Generate/GenerateFlashcardsViewState.cs
  - Components/Pages/Generate/GenerationValidation.cs
  - Components/Pages/Generate/ErrorState.razor
  - Components/Pages/Generate/LoadingOverlay.razor
  - Fiszki.Services/Interfaces/IGenerationService.cs
  - Fiszki.Services/Services/GenerationService.cs
  - Fiszki.Services/Commands/StartGenerationCommand.cs
  - Fiszki.Services/Commands/SaveProposalsCommand.cs
  - Fiszki.Services/Validation/StartGenerationCommandValidator.cs
  - Fiszki.Services/Validation/SaveProposalsCommandValidator.cs
  - Fiszki.Services/Models/Generation/FlashcardProposalDto.cs
  - Fiszki.Services/Mapping/FlashcardMapper.cs
  - Fiszki.Tests/Services/GenerationServiceTests.cs
  - Fiszki.Tests/Services/Validation/ValidatorTests.cs
  - Fiszki.FunctionalTests/Steps/FlashcardSteps.cs
  - Fiszki.FunctionalTests/PageObjects/FlashcardGenerationPage.cs
  - README.md
  - Components/Pages/AboutTechnicalities.razor
  - Fiszki.FunctionalTests/Features/FlashcardCreation.feature
  - Fiszki.Services/Services/LeaderboardService.cs
  - Components/Shared/AiUnavailableReason.razor
  - Fiszki.Services/Interfaces/IFlashcardProposalGenerator.cs
  - Fiszki.Services/Services/AiGeneration/OpenRouterFlashcardProposalGenerator.cs
  - Fiszki.Services/Services/AiGeneration/FakeFlashcardProposalGenerator.cs
  - Fiszki.Services/Interfaces/IAiGenerationAvailability.cs
  - Fiszki.Services/Models/Generation/GenerationFailureKind.cs
  - Fiszki.Services/Models/Generation/GenerationStatusDto.cs
  - Fiszki.Services/Exceptions/AiGenerationUnavailableException.cs
  - Fiszki.Tests/Services/AiGeneration/FlashcardProposalGeneratorTests.cs
  - Fiszki.FunctionalTests/Features/AiGenerationAvailability.feature
  - openspec/specs/ai-generation-availability/spec.md
verified_commit: 093e88ab30eeef6948c48d9d461eac98b16e2019
confidence: medium
---

# AI flashcard generation

## Summary

On the Generate page (`/generate`) a logged-in user pastes a text, picks a language and a
maximum number of cards, and starts generation. The AI returns flashcard **proposals**. The
user reviews them (accept all, reject, edit), then saves the accepted ones, which become
regular flashcards with creation source `Ai`. How the AI is called is in
[[openrouter-integration]]; how a generation job runs in the background is in
[[generation-job-flow]]. Generation needs a usable OpenRouter key, the user's own (saved on the
Account page) or the application's; without one the page says why and offers manual creation
instead, see [[ai-generation-availability]].

## Business rules

For analysts. Each rule says how it is backed: **Gherkin** (a `.feature` scenario), **unit
test**, or **code only** (read from the implementation, no automated test).

### Input

1. **Login is required.** Only authenticated users can open the page. Backed by: code only
   (`Components/Pages/GeneratePage.razor` `Authorize`).
2. **Source text must be 50 to 5000 characters.** The form disables **Generate Flashcards**
   until at least 50 characters are typed and stops typing at 5000; the service enforces the
   same limits. Backed by: unit test for the minimum
   (`Fiszki.Tests/Services/Validation/ValidatorTests.cs` `StartGenerationCommandValidatorTests`),
   code for the maximum
   (`Fiszki.Services/Validation/StartGenerationCommandValidator.cs` `StartGenerationCommandValidator`).
3. **Language is one of `en`, `pl`, `es`, `de`, `fr`** (English, Polish, Spanish, German,
   French); the default is `en`. An unsupported code is rejected. Backed by: unit test
   (`Fiszki.Tests/Services/Validation/ValidatorTests.cs` `StartGenerationCommandValidatorTests`).
   **The chosen language does not change what is generated**, see "Behavior worth knowing".
4. **Maximum cards is 1 to 50; the default is 20.** Typing a value outside the range in the
   form clamps it to 1 or 50; the service rejects values outside the range. Backed by:
   unit test for 0 (`Fiszki.Tests/Services/Validation/ValidatorTests.cs` `StartGenerationCommandValidatorTests`),
   Gherkin sets it to 5
   (`Fiszki.FunctionalTests/Features/FlashcardGeneration.feature`, scenario "Generate flashcards and validate they appear on generation page").
5. **The form is locked while generating.** The text, language and cards fields and the
   Generate button are disabled during generation. Backed by: code only
   (`Components/Pages/Generate/SourceInputForm.razor` `IsGenerating`).

### Generation

6. **Generation runs in the background and the page shows its state.** The page polls about
   every 1.5 seconds and shows "Preparing to generate flashcards...", "Generating
   flashcards...", "Generation completed", "Generation failed" or "Generation canceled".
   A failed generation shows its error instead, see rule 9.
   Backed by: Gherkin for "Generation completed"
   (`Fiszki.FunctionalTests/Features/FlashcardGeneration.feature`, scenario "Generate flashcards and validate they appear on generation page");
   code for the polling (`Components/Pages/GeneratePage.razor.cs` `PollGenerationStatus`).
7. **The AI is asked for at most the requested number of cards.** The request tells the model
   to produce exactly the requested count, and the response schema allows 1 up to that count.
   The code does not check how many cards came back. Backed by: code only
   (`Fiszki.Services/Services/AiGeneration/OpenRouterFlashcardProposalGenerator.cs` `GenerateAsync`).
8. **Each proposal has a front, a back and an example.** The AI writes all three; notes start
   empty. Backed by: code only
   (`Fiszki.Services/Models/Generation/FlashcardProposalDto.cs` `FlashcardProposalDto`).
9. **If the AI call fails, the user sees an error, never sample cards.** No placeholder or
   sample card is created and the job **fails**. A refusal of the key (401) or for lack of
   credits (402) turns the page into the "AI generation is not available" notice (rule 22) and
   updates the key's state; too many requests (429) shows "Too many requests to the AI service.
   Please try again in a moment."; anything else (OpenRouter down, a timeout, a forbidden text, a
   response that cannot be read) shows "AI generation failed. Please try again.". The error comes
   with "Try Again" and "Create flashcard manually". Backed by: unit tests
   (`Fiszki.Tests/Services/GenerationServiceTests.cs` `FailedGeneration_FailsTheJobWithItsKind_AndNoProposals`,
   `RefusalsAboutTheKey_AreReportedToTheKeyStates`); OpenSpec
   (`openspec/specs/ai-generation-availability/spec.md`, requirement "Failed generation shows an error");
   code (`Components/Pages/GeneratePage.razor.cs` `ShowFailureAsync`). Until change
   `add-account-panel-and-ai-availability` (archived on 2026-12-22) every failure was replaced by
   placeholder cards ("Polish Word 1", ...) and the job completed.
10. **Cancel stops the waiting, not the work.** "Cancel Generation" stops polling and shows
    "Generation canceled". The page does not tell the service to cancel, so the AI call still
    runs to completion in the background. Backed by: code only
    (`Components/Pages/GeneratePage.razor.cs` `HandleCancelGeneration`).

### Review

11. **Proposals appear under "Generated Flashcards (X of Y selected)".** Nothing is selected
    at first. Backed by: Gherkin
    (`Fiszki.FunctionalTests/Features/FlashcardGeneration.feature`, scenario "Generate flashcards and validate they appear on generation page")
    for the header and count; selection state from
    `Components/Pages/Generate/FlashcardProposalViewModel.cs` `FromDto`.
12. **There is no way to accept a single card directly.** The review controls are:
    **Accept All** (selects and accepts every card that is not rejected), **Reject All** (rejects
    every card that is not already rejected), per-card **Reject** (X) with **Undo** (which restores the card but leaves it unselected), and per-card
    **Edit**. Editing and saving a card also accepts it. To keep only some cards, use Accept All
    and then reject the unwanted ones. Backed by: Gherkin for Accept All
    (`Fiszki.FunctionalTests/Features/FlashcardGeneration.feature`, scenario "Generate flashcards and validate they appear on generation page");
    code for the rest (`Components/Pages/GeneratePage.razor.cs` `HandleBulkAccept`,
    `Components/Pages/GeneratePage.razor.cs` `HandleBulkReject`,
    `Components/Pages/Generate/ProposalsSection.razor.cs` `OnToggleReject`).
13. **Editing needs a front and a back.** The edit dialog has Front and Back (required) and
    Example and Notes (optional); **Save Changes** is disabled while front or back is empty.
    A rejected card cannot be edited until the rejection is undone. Backed by: code only
    (`Components/Pages/Generate/ProposalReviewDialog.razor` `CanSave`).
14. **Save Selected needs at least one selected card.** The button shows the count, for example
    "Save Selected (5)", and is disabled at zero or while saving. Backed by: Gherkin for enabled
    and count after Accept All
    (`Fiszki.FunctionalTests/Features/FlashcardGeneration.feature`, scenario "Generate flashcards and validate they appear on generation page").

### Saving

15. **Only accepted, non-rejected proposals are saved.** Backed by: unit test
    (`Fiszki.Tests/Services/GenerationServiceTests.cs` `SaveProposalsAsync_WithValidCommand_ShouldSaveAcceptedProposals`,
    `Fiszki.Tests/Services/GenerationServiceTests.cs` `SaveProposalsAsync_WithNoAcceptedProposals_ShouldReturnEmptyList`).
16. **Saved cards are AI flashcards owned by the current user, with front and back only.**
    Example, notes, the AI model name and tags are not stored, so the example the user saw during
    review is lost. Backed by: unit test for ownership and `Ai` source
    (`Fiszki.Tests/Services/GenerationServiceTests.cs` `SaveProposalsAsync_WithValidCommand_ShouldSaveAcceptedProposals`);
    code for what is dropped (`Fiszki.Services/Mapping/FlashcardMapper.cs` `ToEntity`). See [[flashcard-entity]].
17. **Save validation.** At least one proposal must be accepted; front and back are required and
    at most 500 characters; example and notes are at most 1000 characters. The edit dialog does
    not limit length, so an over-long text is only caught when saving, and the user sees
    "Failed to save flashcards: Validation failed". Backed by: code only
    (`Fiszki.Services/Validation/SaveProposalsCommandValidator.cs` `SaveProposalsCommandValidator`).
    These limits are lower than for manual creation, see [[flashcard-content-limits]].
18. **After a successful save the page resets.** The proposals are cleared, the page returns to
    its starting state and the message "Selected flashcards have been saved successfully." is
    shown. Backed by: code only
    (`Components/Pages/GeneratePage.razor.cs` `HandleSaveSelected`). The generation scenario
    stops before saving; a second scenario does save but checks almost nothing, see Test coverage.
19. **Saving does not change the user's generation counters.** `TotalCardsGenerated` and
    `TotalCardsAccepted` are never updated by generation or saving; they only hold seeded test
    values. Backed by: code only (no code writes them).
20. **Unsaved proposals are lost without a warning.** Leaving the page, or reloading, discards
    all proposals. A "leave without saving" dialog exists but is not wired up. Backed by: code
    only (`Components/Pages/Generate/GenerateFlashcardsViewState.cs` `HasUnsavedEdits` is defined
    but unused; the navigation guard in `Components/Pages/GeneratePage.razor.cs` is commented
    out).
21. **"Try Again" resets the page.** When an error is shown (a failed generation, or starting the job
    throws), "Try Again" clears the proposals and returns to the starting state; "Create flashcard
    manually" next to it opens the manual dialog (rule 23). Backed by: code only
    (`Components/Pages/GeneratePage.razor.cs` `HandleRetry`, `Components/Pages/Generate/ErrorState.razor` `OnCreateManually`).

### Availability

22. **AI generation must be available to the user.** Before it shows the form, the page reads the
    user's AI availability. When the key used for the user is missing, rejected or has no credits,
    the page shows "AI generation is not available", the reason, "You can still create flashcards
    manually." and a "Create flashcard manually" button instead of the form, and the service refuses
    to start a generation; when OpenRouter cannot be reached the form stays usable. The keys, states
    and texts are in [[ai-generation-availability]]. Backed by: Gherkin
    (`Fiszki.FunctionalTests/Features/AiGenerationAvailability.feature`, scenario "Without a usable key the Generate page explains why and leads to manual creation");
    unit test (`Fiszki.Tests/Services/GenerationServiceTests.cs` `StartAsync_WithoutAnAvailableKey_IsRefused_AndNothingRuns`);
    code (`Components/Pages/GeneratePage.razor.cs` `RefreshAvailabilityAsync`).
23. **"Create flashcard manually" opens the manual dialog** on the Flashcards page
    (`/flashcards?create=manual`), see [[manual-flashcard-creation]]. Backed by: Gherkin (same
    scenario); code (`Components/Pages/GeneratePage.razor.cs` `HandleCreateManually`).

### Behavior worth knowing (code reading, no tests)

- **The "source text" is used as a topic.** The prompt tells the model to create flashcards
  "about the topic" given by the text. It does not tell the model to extract facts from it, even
  though the form says "text to generate flashcards from".
- **The prompt is written for Polish learners.** Fronts are asked to be Polish and backs English,
  whatever language is selected. The selected language is validated but not used when building the
  prompt (`Fiszki.Services/Services/AiGeneration/OpenRouterFlashcardProposalGenerator.cs` `GenerateAsync`).
- **Only the length of the text you submit is logged, never the text.** The generation logs
  `GenerationQueued` with the job id, the account id, the source text's length, the maximum cards and whose key
  is used, then `GenerationCompleted` or a failure event (`Fiszki.Services/Services/GenerationService.cs`
  `StartAsync`; see [[application-logging]]). Until 2026-12-23 the whole text was written to the log at
  information level, labeled as the topic (removed by change `add-log-export`).
- **The fake model of test mode** returns "Test card N" / "Test answer N" / "Test example N" for the
  requested number of cards without contacting OpenRouter. Local browser tests started with
  `test-mode.sh` without `OPENROUTER_API_KEY` use it; it is never used outside test mode, see
  [[ai-generation-availability]].

## User flow

1. The user opens `/generate`. If AI generation is not available to them, the page shows why and a
   **Create flashcard manually** button instead of the form (rule 22). Otherwise they type or paste
   the text, optionally change language and maximum cards, and click **Generate Flashcards**.
2. A full-screen overlay shows "Generating Flashcards..." with a **Cancel Generation** button.
3. When done, the page shows "Generation completed" and the list under "Generated Flashcards".
4. The user clicks **Accept All**, rejects or edits cards as needed.
5. The user clicks **Save Selected (N)**; the accepted cards are stored and appear on the
   Flashcards page as "AI Generated".

## Implementation

For developers. Layers and wiring: [[application-layers]].

- **Page:** `Components/Pages/GeneratePage.razor` and `Components/Pages/GeneratePage.razor.cs`
  hold the state (`Components/Pages/Generate/GenerateFlashcardsViewState.cs`) and the handlers
  `HandleGenerateSubmit`, `PollGenerationStatus`, `HandleBulkAccept`, `HandleBulkReject`,
  `HandleSaveSelected`, `HandleProposalSave`. The user id for generating and saving comes from the
  `NameIdentifier` claim (`GetUserIdAsync`). Availability: `RefreshAvailabilityAsync` (on load and
  after a key refusal), `ShowFailureAsync` (failed job), `HandleCreateManually`; an
  `AiGenerationUnavailableException` from the service shows the notice instead of an error. The
  reason text comes from `Components/Shared/AiUnavailableReason.razor`.
- **Components:** `SourceInputForm`, `ProposalsSection`, `ProposalReviewDialog`, `LoadingOverlay`,
  `ErrorState` and `EmptyState` in `Components/Pages/Generate/`. `SourceInputForm` and
  `ProposalReviewDialog` are plain Bootstrap markup; `ProposalsSection`, `LoadingOverlay`,
  `ErrorState` and `EmptyState` use MudBlazor. `ErrorState` has "Try Again" and "Create flashcard
  manually".
- **View model:** `Components/Pages/Generate/FlashcardProposalViewModel.cs` `FromDto` marks a
  proposal selected when it is accepted; `ToDto` carries accepted and rejected flags to the
  service.
- **Service contract:** `Fiszki.Services/Interfaces/IGenerationService.cs` `StartAsync`,
  `GetStatusAsync`, `CancelAsync`, `SaveProposalsAsync`.
- **Service logic:** `Fiszki.Services/Services/GenerationService.cs` `StartAsync` validates the
  command (which carries the `UserId`), refuses with `AiGenerationUnavailableException` unless the
  user's AI generation is available or unknown, resolves the key, creates an in-memory job and starts
  the work in the background; a failure ends the job as failed with a
  `Fiszki.Services/Models/Generation/GenerationFailureKind.cs` `GenerationFailureKind` and the message
  `FailedMessage` or `RateLimitedMessage`, see [[generation-job-flow]].
- **Generators:** `Fiszki.Services/Interfaces/IFlashcardProposalGenerator.cs`, implemented by
  `Fiszki.Services/Services/AiGeneration/OpenRouterFlashcardProposalGenerator.cs` (prompt, schema,
  model `openai/gpt-4o-mini`) and, in test mode with the fake model,
  `Fiszki.Services/Services/AiGeneration/FakeFlashcardProposalGenerator.cs`. `SaveProposalsAsync` validates, keeps accepted non-rejected proposals,
  maps them with `Fiszki.Services/Mapping/FlashcardMapper.cs` `ToEntity` and saves in one
  `SaveChangesAsync`.
- **Validation in the page:** `Components/Pages/Generate/GenerationValidation.cs` defines the same
  limits and message helpers, but the page uses only its default-cards constant; the 50, 5000 and
  50 limits are repeated as literals in `Components/Pages/Generate/SourceInputForm.razor.cs`
  `HandleMaxCardsChange` and the form markup.
- **Validators:** `Fiszki.Services/Validation/StartGenerationCommandValidator.cs`
  `StartGenerationCommandValidator`, `Fiszki.Services/Validation/SaveProposalsCommandValidator.cs`
  `SaveProposalsCommandValidator`.
- **Test selectors:** the form and review list expose `data-testid` values such as
  `source-text-input`, `language-select`, `max-cards-input`, `generate-flashcards-button`,
  `accept-all-button`, `reject-all-button`, `save-selected-button`, `proposals-header`,
  `proposal-item`.

### Test coverage

- **Unit tests** (`Fiszki.Tests/Services/GenerationServiceTests.cs`): starting a job, the key
  resolved for the user, the refusal without an available key, one failure kind per error with no
  proposals, refusals reported to the key states, invalid command, status of an existing and an
  unknown job, cancel (existing and unknown), saving only accepted proposals, saving none, invalid
  save command. `Fiszki.Tests/Services/AiGeneration/FlashcardProposalGeneratorTests.cs` covers the
  fake model's cards and the OpenRouter generator (the key it uses, the mapping of the response, a
  failure thrown rather than replaced). The validators are **mocked** in the service tests; the input limits are tested in
  `Fiszki.Tests/Services/Validation/ValidatorTests.cs` `StartGenerationCommandValidatorTests`
  (valid, text too short, unsupported language, zero cards). The maximum text length, the maximum
  and minimum card counts above 1, and `SaveProposalsCommandValidator` are not tested.
- **No test covers** the prompt text or the page logic. The OpenRouter client is tested against
  stubbed HTTP answers, see [[openrouter-integration]].
- **Gherkin** (`Fiszki.FunctionalTests/Features/FlashcardGeneration.feature`) drives the page:
  login, open Generate, enter the sample text (`SampleSourceText`, a Polish text about an
  archaeological site), set 5 cards, generate, see "Generation completed", see proposals and the
  "X of Y selected" header, click Accept All, check all are selected and Save Selected is enabled.
  Browser actions are in `Fiszki.FunctionalTests/PageObjects/FlashcardGenerationPage.cs`.
  `Fiszki.FunctionalTests/Features/AiGenerationAvailability.feature` covers the notice and the way to
  manual creation (rules 22 and 23).
- **Gaps in the scenario:** it never clicks Save Selected. Saving is exercised only by
  `Fiszki.FunctionalTests/Features/FlashcardCreation.feature` (scenario "Login and create flashcards from source text"),
  which generates, clicks Accept All and Save Selected, then opens the Flashcards page. Its checks
  are too weak to prove that anything was saved: "I should see all expected flashcards" passes
  when the collection is empty and when the user only has seeded test flashcards, "I click all
  expected flashcards" does nothing when none are found, and the last step
  (`Fiszki.FunctionalTests/Steps/FlashcardSteps.cs` `ThenAllFlashcardInteractionsShouldBeSuccessful`) has an
  empty body. So saving through the UI is effectively untested end to end. The step "the generated flashcards should contain expected content"
  (`Fiszki.FunctionalTests/Steps/FlashcardSteps.cs` `ThenTheGeneratedFlashcardsShouldContainExpectedContent`)
  checks that there are at least one and at most the requested number of proposals, each with a front
  and a back, so it holds for the fake model and for the real one (until 2026-12-22 it passed when
  any of five words appeared anywhere on the page). Locally `test-mode.sh` without
  `OPENROUTER_API_KEY` runs these scenarios on the fake model; in CI they run only for pull requests,
  against OpenRouter with the pipeline's key and the fake switched off, so an expired key now fails
  them, see [[ci-cd-and-startup]].

## Dependencies and side effects

- Creates flashcards that appear in [[flashcard-deletion]]'s list and can be deleted there.
- Calls an external AI service, see [[openrouter-integration]]; it needs a usable key, the user's own
  (see [[account-settings]]) or the application's, see [[ai-generation-availability]].
- Does not change user counters (rule 19).
- Each saved flashcard adds one point on the [[leaderboard]], the same as a manual one.
- The About Technicalities page describes this feature's AI handling: in-memory generation jobs with
  progress polling, an error with Try Again (never sample cards) when the AI call fails, own API keys
  stored encrypted, token usage logged for every AI response. These claims match the code; they are
  checked in [[information-pages]].

## Discrepancies

Older notes and some UI texts disagree with the code. The code wins (see SCHEMA, trust hierarchy).

- **Text length.** The historical product requirements document (prd.md in the old `.ai` folder)
  and API plan say the text must be 1000 to 10000 characters. The code allows 50 to 5000.
- **Counters.** The API plan says generation and acceptance increase the user's generated and
  accepted counters; no code does that (rule 19). The success metric in the requirements
  (75% of AI cards accepted) therefore cannot be computed from these counters.
- **Logging.** The API plan says the source text must be excluded from logs; the code logs it.
- **HTTP API.** The API plan describes generation endpoints; there is no HTTP API, the page calls
  `IGenerationService` directly, see [[application-layers]].
- **Per-proposal actions.** The historical UI plan (ui-plan-prompted.md in the old `.ai` folder)
  says each proposal can be accepted, edited or rejected. The code has edit and reject per
  proposal but accepts only in bulk (rule 12).
- **Configuration name.** `README.md` shows `OpenRouter__BaseUrl`, but the option read by the code
  is `BaseUri`.

## Related

- [[ai-generation-availability]]
- [[account-settings]]
- [[openrouter-integration]]
- [[generation-job-flow]]
- [[flashcard-content-limits]]
- [[manual-flashcard-creation]]
- [[flashcard-entity]]
- [[flashcard-ownership]]
- [[flashcard-deletion]]
- [[application-layers]]
- [[information-pages]]
- [[ci-cd-and-startup]]
- [[glossary]]
