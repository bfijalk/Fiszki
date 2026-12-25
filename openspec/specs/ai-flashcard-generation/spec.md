# ai-flashcard-generation Specification

## Purpose

Describes how a logged-in user generates flashcard proposals with AI on the Generate page, follows the generation
as it happens, stops it, reviews and selects the proposals, and saves them without losing unsaved work by accident.

## Requirements

### Requirement: Source form
The Generate page SHALL offer a source text of 50 to 5000 characters with a count of the characters typed, a
language, and a maximum number of cards from 1 to 50 with a default of 20. "Generate Flashcards" SHALL be
disabled until the text has at least 50 characters. While a generation runs, the form SHALL be locked.

#### Scenario: Text too short
- **WHEN** the user has typed 49 characters
- **THEN** "Generate Flashcards" is disabled and the page shows that 49 of 5000 characters are typed

#### Scenario: Form locked while generating
- **GIVEN** a generation is running
- **WHEN** the user looks at the form
- **THEN** the text, language, maximum cards and "Generate Flashcards" are disabled

### Requirement: Progress while generating
While a generation runs, the page SHALL show in a panel on the page, without covering the rest of the page, the
stage (waiting for the AI's answer, writing flashcards), "Writing flashcard N of M" where M is the number
requested and N is one more than the number that arrived (at most M), a progress bar of the arrived flashcards
against M, the elapsed time and a Cancel button.

#### Scenario: Waiting for the first flashcard
- **GIVEN** the user requested 5 flashcards
- **WHEN** no flashcard has arrived yet
- **THEN** the panel shows that the page waits for the AI's answer and "Writing flashcard 1 of 5"

#### Scenario: Flashcards arriving
- **GIVEN** the user requested 5 flashcards
- **WHEN** 2 flashcards have arrived
- **THEN** the panel shows "Writing flashcard 3 of 5" and a progress bar at 40%

#### Scenario: Page stays visible
- **WHEN** a generation is running
- **THEN** the source form and the flashcards that arrived stay visible and the page is not covered by an overlay

### Requirement: Flashcards appear as they arrive
Each proposal SHALL appear in the list as soon as the AI has written it completely, with its front, back and
example. Until the generation has ended, the proposals SHALL be shown for reading only: selecting them,
"Accept All", editing and saving SHALL be unavailable.

#### Scenario: Partial list during generation
- **GIVEN** the user requested 5 flashcards
- **WHEN** 2 flashcards have arrived
- **THEN** the list shows those 2 proposals, and their checkboxes, "Accept All", Edit and "Save Selected" are disabled

### Requirement: Completed generation
When a generation ends normally, the page SHALL show "Generation completed" with the number of proposals that
arrived. Fewer proposals than requested SHALL NOT be an error: the page SHALL then also show how many were
requested.

#### Scenario: All requested flashcards
- **WHEN** a generation of 5 flashcards ends with 5 proposals
- **THEN** the page shows "Generation completed" and 5 proposals

#### Scenario: Fewer flashcards than requested
- **WHEN** a generation of 20 flashcards ends with 18 proposals
- **THEN** the page shows "Generation completed", 18 proposals and that 20 were requested, and no error

### Requirement: Cancel stops the generation
While a generation runs, Cancel SHALL stop the request to the AI service, so that the AI writes no further
flashcards for it, and the generation SHALL stay canceled: no proposal SHALL be added after Cancel and the
generation SHALL NOT be shown as completed or failed afterwards.

#### Scenario: Cancel closes the request
- **GIVEN** a generation is running
- **WHEN** the user clicks Cancel
- **THEN** the request to OpenRouter is closed and the page shows "Generation canceled"

#### Scenario: Nothing arrives after Cancel
- **GIVEN** the user cancelled a generation after 2 of 5 flashcards arrived
- **WHEN** the user waits
- **THEN** the page still shows "Generation canceled" and exactly 2 proposals

### Requirement: Cancel keeps the flashcards that arrived
After Cancel, the proposals that arrived SHALL stay on the page and SHALL be available for selecting, editing and
saving like those of a completed generation. A Cancel before the first proposal arrived SHALL return the page to
the form with "Generation canceled".

#### Scenario: Cancel after some flashcards
- **GIVEN** 2 of 5 flashcards have arrived
- **WHEN** the user clicks Cancel
- **THEN** the page shows "Generation canceled" with the 2 proposals, and the user can select and save them

#### Scenario: Cancel before the first flashcard
- **GIVEN** no flashcard has arrived
- **WHEN** the user clicks Cancel
- **THEN** the page shows "Generation canceled", no proposals, and the form is usable

### Requirement: Generation that breaks off keeps its flashcards
When a generation fails after at least one proposal arrived, the page SHALL keep those proposals for selecting,
editing and saving, and SHALL show "AI stopped after N of M flashcards. You can save these or try again." with
"Try Again". It SHALL NOT add placeholder or sample cards. "Try Again" SHALL remove the proposals and show the
form with the source text kept.

#### Scenario: Answer breaks off
- **GIVEN** the user requested 20 flashcards
- **WHEN** the AI's answer breaks off after 12 flashcards arrived
- **THEN** the page shows "AI stopped after 12 of 20 flashcards. You can save these or try again.", "Try Again" and the 12 proposals

#### Scenario: Try again after a break-off
- **GIVEN** the page shows a break-off warning and no proposal is selected
- **WHEN** the user clicks "Try Again"
- **THEN** the warning and the proposals disappear, and the form shows the same source text

### Requirement: Selecting proposals
Each proposal SHALL have a checkbox, and no proposal SHALL be selected when the generation ends. The checkbox
SHALL select or deselect its proposal. "Accept All" SHALL select every proposal. The header SHALL read "Generated
Flashcards (X of Y selected)" and the save button "Save Selected (X)", disabled while X is 0.

#### Scenario: Nothing selected at first
- **WHEN** a generation of 5 flashcards completes
- **THEN** the header reads "Generated Flashcards (0 of 5 selected)" and "Save Selected (0)" is disabled

#### Scenario: Selecting one proposal
- **GIVEN** 5 proposals and none selected
- **WHEN** the user checks the checkbox of one proposal
- **THEN** the header reads "Generated Flashcards (1 of 5 selected)" and "Save Selected (1)" is enabled

#### Scenario: Accept All
- **GIVEN** 5 proposals and one selected
- **WHEN** the user clicks "Accept All"
- **THEN** all 5 proposals are selected and the header reads "Generated Flashcards (5 of 5 selected)"

#### Scenario: Deselecting a proposal
- **GIVEN** all 5 proposals are selected
- **WHEN** the user unchecks one proposal
- **THEN** the header reads "Generated Flashcards (4 of 5 selected)"

### Requirement: Editing a proposal
After the generation has ended, the user SHALL be able to edit a proposal's front, back, example and notes. The
front and the back SHALL be required. Saving the edit SHALL change the proposal and select it.

#### Scenario: Edit selects the proposal
- **GIVEN** a proposal that is not selected
- **WHEN** the user edits its back and saves the change
- **THEN** the proposal shows the new back and is selected

#### Scenario: Required front
- **WHEN** the user clears the front of a proposal in the edit dialog
- **THEN** the change cannot be saved

### Requirement: Saving the selected proposals
"Save Selected" SHALL save only the selected proposals as the user's AI flashcards. After a successful save the
page SHALL remove all proposals, return to the form, and show on the page how many flashcards were saved with a
link to the Flashcards page.

#### Scenario: Save two of five
- **GIVEN** 5 proposals of which 2 are selected
- **WHEN** the user clicks "Save Selected (2)"
- **THEN** 2 flashcards marked as AI generated are added to the user's flashcards, the proposals disappear, and the page says that 2 flashcards were saved with a link to the Flashcards page

### Requirement: Confirmation before unsaved work is lost
While a generation runs, or while at least one selected proposal is not saved, the page SHALL ask for
confirmation in one dialog before an action that would lose them: leaving the page within the application,
including Logout, starting a new generation, or "Try Again". "Stay" SHALL change nothing; confirming SHALL carry
out the action and cancel a running generation.

#### Scenario: Leaving during a generation
- **GIVEN** a generation is running
- **WHEN** the user clicks Flashcards in the menu and then "Leave page"
- **THEN** the generation is cancelled and the Flashcards page opens

#### Scenario: Staying
- **GIVEN** 3 selected proposals are not saved
- **WHEN** the user clicks Leaderboard in the menu and then "Stay"
- **THEN** the Generate page stays with the same proposals and the same selection

#### Scenario: Logout with selected proposals
- **GIVEN** 3 selected proposals are not saved
- **WHEN** the user clicks Logout and then "Stay"
- **THEN** the user is still logged in and the Generate page keeps the proposals

#### Scenario: Generating again with selected proposals
- **GIVEN** 3 selected proposals are not saved
- **WHEN** the user clicks "Generate Flashcards" and then "Discard"
- **THEN** the proposals are removed and the new generation starts

#### Scenario: Nothing to lose
- **GIVEN** a completed generation with 5 proposals and none selected
- **WHEN** the user clicks Flashcards in the menu
- **THEN** the Flashcards page opens without a dialog

### Requirement: Text of the confirmation
The dialog SHALL say either that a generation is still running, with how many of the requested flashcards arrived
so far, or how many selected flashcards are not saved, in the singular for one; then that they will be lost if
the user leaves or continues. Next to "Stay" its confirm button SHALL read "Leave page" when leaving the page and
"Discard" otherwise.

#### Scenario: Running generation before the first flashcard
- **GIVEN** a generation is running and no flashcard has arrived
- **WHEN** the user clicks Account in the menu
- **THEN** the dialog says "Generation is still running. If you leave, it stops." with "Stay" and "Leave page"

#### Scenario: Running generation
- **GIVEN** 7 of 20 flashcards have arrived
- **WHEN** the user clicks Account in the menu
- **THEN** the dialog says "Generation is still running (7 of 20 so far). If you leave, it stops and these flashcards will be lost." with "Stay" and "Leave page"

#### Scenario: Selected proposals when leaving
- **GIVEN** 3 selected proposals are not saved
- **WHEN** the user clicks Account in the menu
- **THEN** the dialog says "You have 3 selected flashcards that are not saved. If you leave, they will be lost." with "Stay" and "Leave page"

#### Scenario: One selected proposal
- **GIVEN** 1 selected proposal is not saved
- **WHEN** the user clicks Account in the menu
- **THEN** the dialog says "You have 1 selected flashcard that is not saved. If you leave, it will be lost."

#### Scenario: Selected proposals when generating again
- **GIVEN** 3 selected proposals are not saved
- **WHEN** the user clicks "Generate Flashcards"
- **THEN** the dialog says "You have 3 selected flashcards that are not saved. If you continue, they will be lost." with "Stay" and "Discard"

### Requirement: Leaving the website with unsaved work
While a generation runs, or while at least one selected proposal is not saved, reloading the page, closing the
browser tab or going to another website SHALL show the browser's own confirmation before the page is left.

#### Scenario: Reload with selected proposals
- **GIVEN** 3 selected proposals are not saved
- **WHEN** the user reloads the page
- **THEN** the browser asks for confirmation before reloading

#### Scenario: Reload with nothing to lose
- **GIVEN** no generation is running and no proposal is selected
- **WHEN** the user reloads the page
- **THEN** the page reloads without a confirmation
