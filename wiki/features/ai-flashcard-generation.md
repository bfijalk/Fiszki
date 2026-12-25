---
title: AI flashcard generation
type: feature
summary: How a logged-in user generates flashcard proposals with AI on the Generate page and follows them as they stream in ("Writing flashcard N of M"), cancels (keeping what arrived), selects proposals with checkboxes, edits and saves them, and is asked before unsaved work is lost; limits, states, the notice when AI generation is not available, the error or break-off warning when a generation fails (no placeholder cards) and what is not saved.
tags: [generation, generate, ai, proposals, flashcards, openrouter, streaming, progress, live-progress, cancel, break-off, source-text, language, max-cards, checkbox, select, accept-all, save-selected, review, edit, leave-warning, unsaved, confirmation, navigation-lock, availability, unavailable, error, try-again, failure, no-placeholder, fake-model, token-usage, logging, bootstrap]
sources:
  - Fiszki.FunctionalTests/Features/FlashcardGeneration.feature
  - Components/Pages/GeneratePage.razor
  - Components/Pages/GeneratePage.razor.cs
  - Components/Pages/Generate/SourceInputForm.razor
  - Components/Pages/Generate/SourceInputForm.razor.cs
  - Components/Pages/Generate/GenerationProgress.razor
  - Components/Pages/Generate/GenerationOutcome.razor
  - Components/Pages/Generate/ProposalsSection.razor
  - Components/Pages/Generate/ProposalsSection.razor.cs
  - Components/Pages/Generate/ProposalCard.razor
  - Components/Pages/Generate/ProposalReviewDialog.razor
  - Components/Pages/Generate/ConfirmLossDialog.razor
  - Components/Pages/Generate/ConfirmLossText.cs
  - Components/Pages/Generate/GeneratePageTexts.cs
  - Components/Pages/Generate/FlashcardProposalViewModel.cs
  - Components/Pages/Generate/GenerateFlashcardsViewState.cs
  - Components/Pages/Generate/GenerationValidation.cs
  - Components/Pages/Generate/ErrorState.razor
  - Components/Layout/NavMenu.razor
  - Components/Pages/Logout.razor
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
  - Fiszki.Tests/Components/Generate/GeneratePageStateTests.cs
  - Fiszki.Tests/Components/Generate/ConfirmLossTextTests.cs
  - Fiszki.FunctionalTests/Steps/FlashcardSteps.cs
  - Fiszki.FunctionalTests/Steps/GenerationReviewSteps.cs
  - Fiszki.FunctionalTests/PageObjects/FlashcardGenerationPage.cs
  - README.md
  - Components/Pages/AboutTechnicalities.razor
  - Fiszki.FunctionalTests/Features/FlashcardCreation.feature
  - Fiszki.Services/Services/LeaderboardService.cs
  - Components/Shared/AiUnavailableReason.razor
  - Fiszki.Services/Interfaces/IFlashcardProposalGenerator.cs
  - Fiszki.Services/Services/AiGeneration/OpenRouterFlashcardProposalGenerator.cs
  - Fiszki.Services/Services/AiGeneration/FakeFlashcardProposalGenerator.cs
  - Fiszki.Services/Services/AiGeneration/FlashcardStreamParser.cs
  - Fiszki.Services/Interfaces/IAiGenerationAvailability.cs
  - Fiszki.Services/Models/Generation/GenerationFailureKind.cs
  - Fiszki.Services/Models/Generation/GenerationStatusDto.cs
  - Fiszki.Services/Exceptions/AiGenerationUnavailableException.cs
  - Fiszki.Services/Exceptions/AiAnswerCutShortException.cs
  - Fiszki.Tests/Services/AiGeneration/FlashcardProposalGeneratorTests.cs
  - Fiszki.FunctionalTests/Features/AiGenerationAvailability.feature
  - openspec/specs/ai-flashcard-generation/spec.md
  - openspec/specs/ai-generation-availability/spec.md
  - openspec/changes/archive/2026-12-24-refresh-generate-page-with-live-progress/tasks.md
verified_commit: 1fa125982ec830e9b3ba99bb9ad0665f4e79101a
confidence: high
---

# AI flashcard generation

## Summary

On the Generate page (`/generate`) a logged-in user pastes a text, picks a language and a
maximum number of cards, and starts generation. The AI's answer is **streamed**: each flashcard
**proposal** appears on the page as soon as the AI has written it, under a progress panel that
says "Writing flashcard N of M". The user can cancel at any time and keep what arrived. When the
generation has ended, the user selects proposals with their checkboxes (or Accept All), edits
them if needed, and saves the selected ones, which become regular flashcards with creation
source `Ai`. Before a running generation or selected proposals would be lost, the page asks in
one confirmation dialog. How the AI is called is in [[openrouter-integration]]; how a generation
job runs in the background is in [[generation-job-flow]]. Generation needs a usable OpenRouter
key, the user's own (saved on the Account page) or the application's; without one the page says
why and offers manual creation instead, see [[ai-generation-availability]]. The page was rebuilt
in this form by change `refresh-generate-page-with-live-progress` (archived on 2026-12-24).

## Business rules

For analysts. Each rule says how it is backed: **Gherkin** (a `.feature` scenario), **OpenSpec**
(a requirement), **unit test**, or **code only** (read from the implementation, no automated
test).

### Input

1. **Login is required.** Only authenticated users can open the page. Backed by: code only
   (`Components/Pages/GeneratePage.razor` `Authorize`).
2. **Source text must be 50 to 5000 characters.** The form shows how many characters are typed
   ("49 / 5000 characters", red below 50), disables **Generate Flashcards** until at least 50
   characters are typed and stops typing at 5000; the service enforces the same limits. Backed by:
   OpenSpec (`openspec/specs/ai-flashcard-generation/spec.md`, requirement "Source form"); unit test
   for the minimum (`Fiszki.Tests/Services/Validation/ValidatorTests.cs` `StartGenerationCommandValidatorTests`),
   code for the maximum
   (`Fiszki.Services/Validation/StartGenerationCommandValidator.cs` `StartGenerationCommandValidator`).
3. **Language is one of `en`, `pl`, `es`, `de`, `fr`** (English, Polish, Spanish, German,
   French); the default is `en`. An unsupported code is rejected. Backed by: unit test
   (`Fiszki.Tests/Services/Validation/ValidatorTests.cs` `StartGenerationCommandValidatorTests`).
   **The chosen language does not change what is generated**, see "Behavior worth knowing".
4. **Maximum cards is 1 to 50; the default is 20.** Typing a value outside the range in the
   form clamps it to 1 or 50; the service rejects values outside the range. Backed by:
   unit test for 0 (`Fiszki.Tests/Services/Validation/ValidatorTests.cs` `StartGenerationCommandValidatorTests`),
   Gherkin sets it to 5 and 20
   (`Fiszki.FunctionalTests/Features/FlashcardGeneration.feature`, scenario "Generate flashcards and validate they appear on generation page").
5. **The form is locked while generating.** The text, language and cards fields and the
   Generate button are disabled while a generation runs. Backed by: OpenSpec
   (`openspec/specs/ai-flashcard-generation/spec.md`, requirement "Source form"); code
   (`Components/Pages/Generate/SourceInputForm.razor` `IsGenerating`).

### Generation and progress

6. **The page shows the progress while the flashcards arrive.** In a panel on the page (no
   overlay; the form and the proposals stay visible) it shows the stage ("Waiting for the AI's
   answer" until the first card, then "The AI is writing your flashcards"), **"Writing flashcard
   N of M"** where M is the number requested and N one more than the number that arrived (at most
   M), a progress bar of the arrived cards against M, the elapsed time and a **Cancel** button.
   The page reads the job's state every 500 ms. Backed by: Gherkin
   (`Fiszki.FunctionalTests/Features/FlashcardGeneration.feature`, scenario "The progress counts the flashcards before the generation completes");
   OpenSpec (`openspec/specs/ai-flashcard-generation/spec.md`, requirement "Progress while generating");
   unit tests (`Fiszki.Tests/Components/Generate/GeneratePageStateTests.cs` `Progress_CountsTheCardBeingWritten_AndTheShareThatArrived`);
   code (`Components/Pages/GeneratePage.razor.cs` `PollGenerationStatus`, `Components/Pages/Generate/GeneratePageTexts.cs` `Writing`).
7. **Flashcards appear as they arrive, for reading only.** Each proposal is added to the list as
   soon as the AI has written it completely. Until the generation has ended, checkboxes, Accept
   All, Edit and Save Selected are disabled. Backed by: OpenSpec
   (`openspec/specs/ai-flashcard-generation/spec.md`, requirement "Flashcards appear as they arrive");
   unit test (`Fiszki.Tests/Services/GenerationServiceTests.cs` `Proposals_AreVisible_WhileTheJobGenerates_InTheirOrder`);
   code (`Components/Pages/GeneratePage.razor` `ProposalsSection` with `Disabled`).
8. **A completed generation says how many arrived; fewer than requested is not an error.** The
   page shows "Generation completed: 5 flashcards." and, when fewer arrived, also how many were
   requested ("Generation completed: 18 flashcards (20 requested)."). The real model often stops
   early: two 50-card requests ended normally after 36 and 37 cards (measured on 2026-12-24).
   Backed by: Gherkin for "Generation completed"
   (`Fiszki.FunctionalTests/Features/FlashcardGeneration.feature`, scenario "Generate flashcards and validate they appear on generation page");
   OpenSpec (`openspec/specs/ai-flashcard-generation/spec.md`, requirement "Completed generation");
   unit tests (`Fiszki.Tests/Services/GenerationServiceTests.cs` `AGeneration_WithFewerCardsThanRequested_Completes`,
   `Fiszki.Tests/Components/Generate/GeneratePageStateTests.cs` `Completed_SaysHowManyArrived_AndHowManyWereRequestedWhenFewer`);
   the measurement in `openspec/changes/archive/2026-12-24-refresh-generate-page-with-live-progress/tasks.md` (task 2.4).
9. **The AI is asked for at most the requested number of cards.** The request tells the model
   to produce exactly the requested count, the response schema allows 1 up to that count, and
   cards beyond it are ignored. Backed by: code (`Fiszki.Services/Services/AiGeneration/OpenRouterFlashcardProposalGenerator.cs` `StreamAsync`,
   `Fiszki.Services/Services/AiGeneration/FlashcardStreamParser.cs` `Append`).
10. **Each proposal has a front, a back and an example.** The AI writes all three; notes start
    empty. A card without one of them makes the answer unreadable. Backed by: code
    (`Fiszki.Services/Models/Generation/FlashcardProposalDto.cs` `FlashcardProposalDto`,
    `Fiszki.Services/Services/AiGeneration/FlashcardStreamParser.cs` `Append`).
11. **If the AI call fails before the first card, the user sees an error, never sample cards.**
    No placeholder or sample card is created and the job **fails**. A refusal of the key (401) or for
    lack of credits (402) turns the page into the "AI generation is not available" notice (rule 26)
    and updates the key's state; too many requests (429) shows "Too many requests to the AI service.
    Please try again in a moment."; anything else (OpenRouter down, a timeout, a forbidden text, a
    response that cannot be read) shows "AI generation failed. Please try again.". The error comes
    with "Try Again" and "Create flashcard manually". Backed by: unit tests
    (`Fiszki.Tests/Services/GenerationServiceTests.cs` `FailedGeneration_FailsTheJobWithItsKind_AndNoProposals`,
    `RefusalsAboutTheKey_AreReportedToTheKeyStates`); OpenSpec
    (`openspec/specs/ai-generation-availability/spec.md`, requirement "Failed generation shows an error");
    code (`Components/Pages/GeneratePage.razor.cs` `ShowFailureAsync`). Until change
    `add-account-panel-and-ai-availability` (archived on 2026-12-22) every failure was replaced by
    placeholder cards ("Polish Word 1", ...) and the job completed.
12. **A generation that breaks off keeps its flashcards.** When the answer fails after at least one
    card arrived (an error inside the stream, a connection that drops, no new part for the idle
    timeout, or an answer cut by its token limit), the cards that arrived stay on the page and can be
    selected, edited and saved, with the warning "AI stopped after 12 of 20 flashcards. You can save
    these or try again." and **Try Again**. No sample card is added. Backed by: OpenSpec
    (`openspec/specs/ai-flashcard-generation/spec.md`, requirement "Generation that breaks off keeps its flashcards");
    unit tests (`Fiszki.Tests/Services/GenerationServiceTests.cs` `AFailurePartWay_KeepsTheProposalsThatArrived`,
    `AnAnswerCutShort_FailsAsCutShort_KeepingItsProposals`); code (`Components/Pages/GeneratePage.razor.cs` `ShowFailureAsync`).
13. **Cancel stops the generation and keeps what arrived.** **Cancel** closes the request to the AI,
    so the model writes no more cards for it, and the generation stays canceled: no card is added
    afterwards and it is never shown as completed or failed. The page shows "Generation canceled: 2
    of 5 flashcards arrived. You can still select and save them." with those cards, or "Generation
    canceled." and the form when none had arrived. Leaving the page during a generation (after
    confirming, rule 23) cancels it the same way. Backed by: Gherkin
    (`Fiszki.FunctionalTests/Features/FlashcardGeneration.feature`, scenario "Cancel keeps the flashcards that arrived");
    OpenSpec (`openspec/specs/ai-flashcard-generation/spec.md`, requirements "Cancel stops the generation" and "Cancel keeps the flashcards that arrived");
    unit tests (`Fiszki.Tests/Services/GenerationServiceTests.cs` `Cancel_StopsTheGenerator_AndReturnsTheProposalsItKept`,
    `ACanceledJob_GetsNoMoreProposals_AndStaysCanceled_WhateverTheGeneratorDoesNext`); code
    (`Components/Pages/GeneratePage.razor.cs` `HandleCancelGeneration`). Until change
    `refresh-generate-page-with-live-progress` Cancel only stopped the page from waiting while the AI
    call ran on.

### Review

14. **Proposals are cards with a checkbox; nothing is selected at first.** They appear as a grid of
    cards (question, answer, example) under "Generated Flashcards (X of Y selected)". Backed by:
    Gherkin (`Fiszki.FunctionalTests/Features/FlashcardGeneration.feature`, scenario "Selecting a single proposal");
    OpenSpec (`openspec/specs/ai-flashcard-generation/spec.md`, requirement "Selecting proposals");
    unit test (`Fiszki.Tests/Components/Generate/GeneratePageStateTests.cs` `NewProposals_AreNotSelected`);
    code (`Components/Pages/Generate/FlashcardProposalViewModel.cs` `FromDto`).
15. **Each proposal can be selected or deselected on its own; Accept All selects every one.** A
    proposal that is not selected is not saved; there is no separate "rejected" state any more.
    Reject, Undo and Reject All were removed. Backed by: Gherkin for one card and for Accept All
    (`Fiszki.FunctionalTests/Features/FlashcardGeneration.feature`, scenarios "Selecting a single proposal" and
    "Generate flashcards and validate they appear on generation page"); code
    (`Components/Pages/GeneratePage.razor.cs` `HandleToggleSelected`, `HandleBulkAccept`).
16. **Editing needs a front and a back, and selects the card.** The edit dialog has Front and Back
    (required) and Example and Notes (optional); **Save Changes** is disabled while front or back is
    empty. Saving an edit changes the card and selects it. Backed by: OpenSpec
    (`openspec/specs/ai-flashcard-generation/spec.md`, requirement "Editing a proposal"); code
    (`Components/Pages/Generate/ProposalReviewDialog.razor` `CanSave`,
    `Components/Pages/GeneratePage.razor.cs` `HandleProposalSave`).
17. **Save Selected needs at least one selected card.** The button shows the count, for example
    "Save Selected (5)", and is disabled at zero, while generating or while saving. Backed by:
    Gherkin (`Fiszki.FunctionalTests/Features/FlashcardGeneration.feature`, scenarios "Selecting a single proposal" and
    "Generate flashcards and validate they appear on generation page").

### Saving

18. **Only selected proposals are saved.** The page sends a selected proposal as accepted and any
    other as not accepted; the service keeps accepted, non-rejected proposals. Backed by: unit tests
    (`Fiszki.Tests/Services/GenerationServiceTests.cs` `SaveProposalsAsync_WithValidCommand_ShouldSaveAcceptedProposals`,
    `Fiszki.Tests/Services/GenerationServiceTests.cs` `SaveProposalsAsync_WithNoAcceptedProposals_ShouldReturnEmptyList`,
    `Fiszki.Tests/Components/Generate/GeneratePageStateTests.cs` `ToDto_SendsASelectedProposalAsAccepted_AndNoneAsRejected`).
19. **Saved cards are AI flashcards owned by the current user, with front and back only.**
    Example, notes, the AI model name and tags are not stored, so the example the user saw during
    review is lost. Backed by: unit test for ownership and `Ai` source
    (`Fiszki.Tests/Services/GenerationServiceTests.cs` `SaveProposalsAsync_WithValidCommand_ShouldSaveAcceptedProposals`);
    code for what is dropped (`Fiszki.Services/Mapping/FlashcardMapper.cs` `ToEntity`). See [[flashcard-entity]].
20. **Save validation.** At least one proposal must be accepted; front and back are required and
    at most 500 characters; example and notes are at most 1000 characters. The edit dialog does
    not limit length, so an over-long text is only caught when saving, and the page shows
    "Failed to save flashcards: Validation failed" above the list. Backed by: code only
    (`Fiszki.Services/Validation/SaveProposalsCommandValidator.cs` `SaveProposalsCommandValidator`,
    `Components/Pages/GeneratePage.razor.cs` `HandleSaveSelected`).
    These limits are lower than for manual creation, see [[flashcard-content-limits]].
21. **After a successful save the page returns to the form.** All proposals are removed (also the
    unselected ones) and the page shows "Saved 2 flashcards." with the link "View your collection"
    to the Flashcards page; the source text stays. Backed by: OpenSpec
    (`openspec/specs/ai-flashcard-generation/spec.md`, requirement "Saving the selected proposals");
    code (`Components/Pages/GeneratePage.razor.cs` `HandleSaveSelected`,
    `Components/Pages/Generate/GeneratePageTexts.cs` `Saved`). Until 2026-12-24 a message box said
    "Selected flashcards have been saved successfully.".
22. **Saving does not change the user's generation counters.** `TotalCardsGenerated` and
    `TotalCardsAccepted` are never updated by generation or saving; they only hold seeded test
    values. Backed by: code only (no code writes them).

### Unsaved work

23. **The page asks before a running generation or selected proposals are lost.** While a
    generation runs or at least one proposal is selected and not saved, leaving the page within the
    application (menu links, Logout, "Create flashcard manually"), starting a new generation, or
    Try Again first opens **one** dialog. **Stay** (the primary button) changes nothing; the confirm
    button ("Leave page" when leaving, "Discard" otherwise) carries out the action and cancels a
    running generation. With no generation running and nothing selected, nothing is asked: unselected
    proposals are lost without a question. Backed by: Gherkin
    (`Fiszki.FunctionalTests/Features/FlashcardGeneration.feature`, scenarios "Leaving during a generation asks first and stops it",
    "Staying keeps the selected proposals", "No confirmation without selected proposals" and "Logout with selected proposals asks first");
    OpenSpec (`openspec/specs/ai-flashcard-generation/spec.md`, requirement "Confirmation before unsaved work is lost");
    code (`Components/Pages/GeneratePage.razor.cs` `ConfirmLeaveAsync`, `ConfirmLossAsync`,
    `Components/Pages/Generate/GenerateFlashcardsViewState.cs` `HasWorkToLose`). Until 2026-12-24 proposals were lost
    without any warning.
24. **The dialog's text depends on the situation.** A running generation: "Generation is still
    running (7 of 20 so far). If you leave, it stops and these flashcards will be lost." (or
    "Generation is still running. If you leave, it stops." before the first card); selected
    proposals: "You have 3 selected flashcards that are not saved. If you leave, they will be lost."
    (singular for one; "If you continue" when generating again or trying again). The count of a
    running generation goes on while the dialog is open; if the generation ends with nothing
    selected, the dialog closes and the action goes on. Backed by: OpenSpec
    (`openspec/specs/ai-flashcard-generation/spec.md`, requirement "Text of the confirmation");
    unit tests (`Fiszki.Tests/Components/Generate/ConfirmLossTextTests.cs` `ARunningGeneration`, `SelectedProposals_WhenLeaving`,
    `OneSelectedProposal`, `SelectedProposals_WhenGeneratingAgain`); code (`Components/Pages/Generate/ConfirmLossText.cs` `For`).
25. **The browser asks before a reload or a close with unsaved work.** In the same situations,
    reloading, closing the tab or going to another website shows the browser's own confirmation,
    whose text the page cannot set. Backed by: Gherkin
    (`Fiszki.FunctionalTests/Features/FlashcardGeneration.feature`, scenario "The browser asks before a reload with selected proposals");
    OpenSpec (`openspec/specs/ai-flashcard-generation/spec.md`, requirement "Leaving the website with unsaved work").

### Availability

26. **AI generation must be available to the user.** Before it shows the form, the page reads the
    user's AI availability. When the key used for the user is missing, rejected or has no credits,
    the page shows "AI generation is not available", the reason, "You can still create flashcards
    manually." and a "Create flashcard manually" button instead of the form, and the service refuses
    to start a generation; when OpenRouter cannot be reached the form stays usable. The keys, states
    and texts are in [[ai-generation-availability]]. Backed by: Gherkin
    (`Fiszki.FunctionalTests/Features/AiGenerationAvailability.feature`, scenario "Without a usable key the Generate page explains why and leads to manual creation");
    unit test (`Fiszki.Tests/Services/GenerationServiceTests.cs` `StartAsync_WithoutAnAvailableKey_IsRefused_AndNothingRuns`);
    code (`Components/Pages/GeneratePage.razor.cs` `RefreshAvailabilityAsync`).
27. **"Create flashcard manually" opens the manual dialog** on the Flashcards page
    (`/flashcards?create=manual`), see [[manual-flashcard-creation]]. Backed by: Gherkin (same
    scenario); code (`Components/Pages/GeneratePage.razor.cs` `HandleCreateManually`).
28. **"Try Again" returns to the form.** After an error or a break-off, Try Again removes the
    proposals and the message and shows the form with the same source text (asking first when
    selected proposals would be lost, rule 23). Backed by: OpenSpec
    (`openspec/specs/ai-generation-availability/spec.md`, requirement "Failed generation shows an error";
    `openspec/specs/ai-flashcard-generation/spec.md`, requirement "Generation that breaks off keeps its flashcards");
    code (`Components/Pages/GeneratePage.razor.cs` `HandleRetry`, `Components/Pages/Generate/ErrorState.razor` `OnCreateManually`).

### Behavior worth knowing (code reading, no tests)

- **The "source text" is used as a topic.** The prompt tells the model to create flashcards
  "about the topic" given by the text. It does not tell the model to extract facts from it, even
  though the form says the AI proposes flashcards "from this text".
- **The prompt is written for Polish learners.** Fronts are asked to be Polish and backs English,
  whatever language is selected. The selected language is validated but not used when building the
  prompt (`Fiszki.Services/Services/AiGeneration/OpenRouterFlashcardProposalGenerator.cs` `StreamAsync`).
- **The answer's token limit grows with the cards requested** (200 plus 120 per card), so a full
  50-card answer fits; the former fixed limit of 2000 tokens would have cut one (about 45 tokens per
  card measured) (`Fiszki.Services/Services/AiGeneration/OpenRouterFlashcardProposalGenerator.cs` `MaxTokensFor`).
- **Only the length of the text you submit is logged, never the text or the cards.** The generation logs
  `GenerationQueued` with the job id, the account id, the source text's length, the maximum cards and whose key
  is used, then `GenerationCompleted`, `GenerationCancelled` or a failure event with the number of cards that
  arrived; nothing is logged per card above Debug (`Fiszki.Services/Services/GenerationService.cs`
  `StartAsync`; see [[application-logging]]). Until 2026-12-23 the whole text was written to the log at
  information level, labeled as the topic (removed by change `add-log-export`).
- **The fake model of test mode** returns "Test card N" / "Test answer N" / "Test example N" for the
  requested number of cards without contacting OpenRouter, one at a time with a pause of
  `OpenRouter:FakeModelCardDelay` (150 ms by default, 0 in `appsettings.Test.json`), so progress and
  Cancel can be seen locally. Local browser tests started with `test-mode.sh` without
  `OPENROUTER_API_KEY` use it; it is never used outside test mode, see [[ai-generation-availability]].

## User flow

1. The user opens `/generate`. If AI generation is not available to them, the page shows why and a
   **Create flashcard manually** button instead of the form (rule 26). Otherwise they type or paste
   the text, optionally change language and maximum cards, and click **Generate Flashcards**.
2. The progress panel shows "Writing flashcard N of M", the bar and the elapsed time; the flashcards
   appear below it one by one. The user may click **Cancel** (rule 13).
3. When done, the page says "Generation completed: N flashcards." (or that it was canceled or broke
   off) above the cards.
4. The user checks the cards they want (or clicks **Accept All**) and edits any of them.
5. The user clicks **Save Selected (N)**; the selected cards are stored, the page says how many were
   saved and links to the Flashcards page, where they appear as "AI Generated". Leaving before saving
   asks first (rule 23).

## Implementation

For developers. Layers and wiring: [[application-layers]].

- **Page:** `Components/Pages/GeneratePage.razor` and `Components/Pages/GeneratePage.razor.cs`
  hold the state (`Components/Pages/Generate/GenerateFlashcardsViewState.cs`) and the handlers
  `HandleGenerateSubmit`, `PollGenerationStatus` (every `PollIntervalMs`, 500 ms; each poll renders
  itself with `StateHasChanged`, because an event handler renders only at its start and its end),
  `ApplyStatusAsync`, `ShowFailureAsync`, `HandleCancelGeneration`, `HandleRetry`, `HandleBulkAccept`,
  `HandleToggleSelected`, `HandleSaveSelected` and `HandleProposalSave`. Proposals are merged by id
  (`Components/Pages/Generate/GenerateFlashcardsViewState.cs` `MergeProposals`), so a poll never replaces a
  card the user sees. The user id comes from the `NameIdentifier` claim (`GetUserIdAsync`).
  Availability: `RefreshAvailabilityAsync` (on load and after a key refusal), `HandleCreateManually`; an
  `AiGenerationUnavailableException` from the service shows the notice instead of an error. `Dispose`
  cancels a running job.
- **Leaving:** a `NavigationLock` is rendered only while `HasWorkToLose` is true or a confirmation is
  open, so other navigations work as on any page; `ConfirmLeaveAsync` asks through `ConfirmLossAsync` and
  remembers a confirmed leave (`_leaving`), because the next page may navigate again at once (the Logout
  page goes on to Home). The menu's Logout goes through `/logout` so the question comes before logging
  out (`Components/Layout/NavMenu.razor` `Logout`, `Components/Pages/Logout.razor`); see [[user-login-and-logout]].
- **Components** in `Components/Pages/Generate/`, all Bootstrap since 2026-12-24 (no MudBlazor):
  `SourceInputForm` (counter), `GenerationProgress` (stage, count, bar, elapsed time, Cancel),
  `GenerationOutcome` (completed, canceled, break-off with Try Again, save result), `ErrorState`
  (error with Try Again and Create flashcard manually), `EmptyState` (three steps), `ProposalsSection`
  (sticky action bar) with `ProposalCard`, `ProposalReviewDialog` (edit modal) and `ConfirmLossDialog`.
  The texts come from `Components/Pages/Generate/GeneratePageTexts.cs` and
  `Components/Pages/Generate/ConfirmLossText.cs`. `LoadingOverlay` and `UnsavedChangesDialog` were deleted.
- **View model:** `Components/Pages/Generate/FlashcardProposalViewModel.cs` has one `Selected` flag;
  `FromDto` starts unselected and `ToDto` sends a selected proposal as accepted, never as rejected.
- **Service contract:** `Fiszki.Services/Interfaces/IGenerationService.cs` `StartAsync`,
  `GetStatusAsync`, `CancelAsync` (returns the job's state after the cancel), `SaveProposalsAsync`.
- **Service logic:** `Fiszki.Services/Services/GenerationService.cs` `StartAsync` validates the
  command (which carries the `UserId`), refuses with `AiGenerationUnavailableException` unless the
  user's AI generation is available or unknown, resolves the key, creates an in-memory job and starts
  `RunAsync` on the job's own cancellation; proposals are added as they arrive and a final state is never
  left, see [[generation-job-flow]]. A failure ends the job as failed with a
  `Fiszki.Services/Models/Generation/GenerationFailureKind.cs` `GenerationFailureKind`, the proposals that arrived,
  and the message `FailedMessage` or `RateLimitedMessage`.
- **Generators:** `Fiszki.Services/Interfaces/IFlashcardProposalGenerator.cs` `StreamAsync`, implemented by
  `Fiszki.Services/Services/AiGeneration/OpenRouterFlashcardProposalGenerator.cs` (prompt, schema,
  model `openai/gpt-4o-mini`, streamed through `Fiszki.Services/Services/AiGeneration/FlashcardStreamParser.cs`)
  and, in test mode with the fake model, `Fiszki.Services/Services/AiGeneration/FakeFlashcardProposalGenerator.cs`.
  `SaveProposalsAsync` validates, keeps accepted non-rejected proposals, maps them with
  `Fiszki.Services/Mapping/FlashcardMapper.cs` `ToEntity` and saves in one `SaveChangesAsync`.
- **Validation in the page:** `Components/Pages/Generate/GenerationValidation.cs` holds the limits the form
  uses (`MinSourceLength`, `MaxSourceLength`, `MaxAllowedCards`, `DefaultMaxCards`); its message helpers are unused.
- **Validators:** `Fiszki.Services/Validation/StartGenerationCommandValidator.cs`
  `StartGenerationCommandValidator`, `Fiszki.Services/Validation/SaveProposalsCommandValidator.cs`
  `SaveProposalsCommandValidator`.
- **Test selectors:** `source-text-input`, `source-text-counter`, `language-select`, `max-cards-input`,
  `generate-flashcards-button`, `generation-progress`, `generation-progress-count`, `generation-progress-bar`,
  `cancel-generation-button`, `generation-outcome-message`, `proposals-header`, `proposal-item`,
  `proposal-checkbox`, `accept-all-button`, `save-selected-button`, `confirm-loss-dialog`,
  `confirm-loss-message`, `confirm-loss-stay`, `confirm-loss-confirm`.

### Test coverage

- **Unit tests** (`Fiszki.Tests/Services/GenerationServiceTests.cs`): starting a job, the key
  resolved for the user, the refusal without an available key, one failure kind per error, refusals
  reported to the key states, invalid command, status of an existing and an unknown job; proposals
  visible while generating, fewer cards than requested, a failure part way and an answer cut short
  keeping their proposals, Cancel stopping the generator and staying final, disposing the service;
  saving only accepted proposals, saving none, invalid save command; and the log events.
  `Fiszki.Tests/Services/AiGeneration/FlashcardProposalGeneratorTests.cs` covers the fake model (order,
  pause, cancellation) and the OpenRouter generator (the key, cards returned before the rest of the
  answer, the token limit, an answer cut short or incomplete, a failure thrown rather than replaced).
  `Fiszki.Tests/Components/Generate/GeneratePageStateTests.cs` and
  `Fiszki.Tests/Components/Generate/ConfirmLossTextTests.cs` cover the page's merge, progress, outcome
  and dialog texts. The validators are **mocked** in the service tests; the input limits are tested in
  `Fiszki.Tests/Services/Validation/ValidatorTests.cs` `StartGenerationCommandValidatorTests`
  (valid, text too short, unsupported language, zero cards). The maximum text length, the maximum
  and minimum card counts above 1, and `SaveProposalsCommandValidator` are not tested.
- **No test covers** the prompt text. The OpenRouter client is tested against stubbed HTTP and
  streamed answers, see [[openrouter-integration]].
- **Gherkin** (`Fiszki.FunctionalTests/Features/FlashcardGeneration.feature`, nine scenarios) drives
  the page: the original scenario (5 cards, "Generation completed", the "X of Y selected" header,
  Accept All, Save Selected enabled), the progress count, selecting one card, Cancel keeping the cards,
  and the confirmation (leaving during a generation, Stay, no question with nothing selected, Logout,
  the browser's confirmation on reload). Browser actions are in
  `Fiszki.FunctionalTests/PageObjects/FlashcardGenerationPage.cs` (which waits for the outcome, not the
  list, because the list appears while cards stream in) and `Fiszki.FunctionalTests/Steps/GenerationReviewSteps.cs`.
  `Fiszki.FunctionalTests/Features/AiGenerationAvailability.feature` covers the notice and the way to
  manual creation (rules 26 and 27).
- **Gaps:** saving through the UI is still checked weakly. Saving is exercised only by
  `Fiszki.FunctionalTests/Features/FlashcardCreation.feature` (scenario "Login and create flashcards from source text"),
  which generates, clicks Accept All and Save Selected, then opens the Flashcards page; "I should see all
  expected flashcards" passes when the collection is empty and when the user only has seeded test
  flashcards, "I click all expected flashcards" does nothing when none are found, and the last step
  (`Fiszki.FunctionalTests/Steps/FlashcardSteps.cs` `ThenAllFlashcardInteractionsShouldBeSuccessful`) has an
  empty body. The step "the generated flashcards should contain expected content"
  (`Fiszki.FunctionalTests/Steps/FlashcardSteps.cs` `ThenTheGeneratedFlashcardsShouldContainExpectedContent`)
  checks at least one and at most the requested number of proposals, each with a front and a back, so it
  holds for the fake model and for the real one. Locally `test-mode.sh` without `OPENROUTER_API_KEY` runs
  these scenarios on the fake model; in CI they run only for pull requests, against OpenRouter with the
  pipeline's key and the fake switched off, see [[ci-cd-and-startup]].

## Dependencies and side effects

- Creates flashcards that appear in [[flashcard-deletion]]'s list and can be deleted there.
- Calls an external AI service, see [[openrouter-integration]]; it needs a usable key, the user's own
  (see [[account-settings]]) or the application's, see [[ai-generation-availability]]. Cancel and leaving
  the page close the request, which stops the model and its billing.
- Does not change user counters (rule 22).
- Each saved flashcard adds one point on the [[leaderboard]], the same as a manual one.
- Changes how the menu's Logout works for every page (it goes through `/logout`), see [[site-navigation]].
- The About Technicalities page describes this feature's AI handling: in-memory generation jobs with
  progress polling, an error with Try Again (never sample cards) when the AI call fails, own API keys
  stored encrypted, token usage logged for every AI response. These claims match the code; they are
  checked in [[information-pages]].

## Discrepancies

Older notes and some UI texts disagree with the code. The code wins (see SCHEMA, trust hierarchy).

- **Text length.** The historical product requirements document (prd.md in the old `.ai` folder)
  and API plan say the text must be 1000 to 10000 characters. The code allows 50 to 5000.
- **Counters.** The API plan says generation and acceptance increase the user's generated and
  accepted counters; no code does that (rule 22). The success metric in the requirements
  (75% of AI cards accepted) therefore cannot be computed from these counters.
- **HTTP API.** The API plan describes generation endpoints; there is no HTTP API, the page calls
  `IGenerationService` directly, see [[application-layers]].
- **Per-proposal actions.** The historical UI plan (ui-plan-prompted.md in the old `.ai` folder)
  says each proposal can be accepted, edited or rejected. Since 2026-12-24 each proposal can be
  selected (accepted) and edited on its own; rejecting is not selecting it (rule 15).
- **Configuration name.** `README.md` shows `OpenRouter__BaseUrl`, but the option read by the code
  is `BaseUri`.

## Related

- [[ai-generation-availability]]
- [[account-settings]]
- [[openrouter-integration]]
- [[generation-job-flow]]
- [[application-logging]]
- [[flashcard-content-limits]]
- [[manual-flashcard-creation]]
- [[flashcard-entity]]
- [[flashcard-ownership]]
- [[flashcard-deletion]]
- [[application-layers]]
- [[information-pages]]
- [[site-navigation]]
- [[user-login-and-logout]]
- [[ci-cd-and-startup]]
- [[glossary]]
