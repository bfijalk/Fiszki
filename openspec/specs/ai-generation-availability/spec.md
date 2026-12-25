# ai-generation-availability Specification

## Purpose

Decides whether AI flashcard generation is available to a user, with which OpenRouter key, and what the
user sees when it is not available or when a generation fails, so that a missing or unusable key never
breaks the website and never produces fake flashcards.

## Requirements

### Requirement: Key used for a user
The system SHALL use the user's own OpenRouter API key when the user has saved one, otherwise the
application's key from configuration, otherwise no key. When the user's own key is rejected or has no
credits, the system SHALL NOT use the application's key in its place.

#### Scenario: Own key
- **GIVEN** the user saved their own key and the application also has a key
- **WHEN** the user generates flashcards
- **THEN** the request to OpenRouter uses the user's own key

#### Scenario: No own key
- **GIVEN** the user has no own key and the application has a key
- **WHEN** the user generates flashcards
- **THEN** the request to OpenRouter uses the application's key

#### Scenario: Own key rejected
- **GIVEN** the user's own key is rejected by OpenRouter and the application's key works
- **WHEN** the user opens the Generate page
- **THEN** AI generation is shown as not available because the user's key was rejected

### Requirement: States of a key
For each user the system SHALL know one of four states: not configured (no key), rejected (OpenRouter
does not accept the key: wrong, revoked or expired), no credits (the key or its account cannot pay for
requests), or available. AI generation SHALL be available only in the available state.

#### Scenario: No key at all
- **GIVEN** the user has no own key and the application has no key
- **WHEN** the system determines the state
- **THEN** the state is not configured and OpenRouter is not contacted

#### Scenario: Key refused as unauthorized
- **GIVEN** OpenRouter answers the key check for the user's key as unauthorized
- **WHEN** the system determines the state
- **THEN** the state is rejected

#### Scenario: Spending limit used up
- **GIVEN** OpenRouter reports that the key's spending limit has nothing left
- **WHEN** the system determines the state
- **THEN** the state is no credits

#### Scenario: Working key
- **GIVEN** OpenRouter accepts the key and reports no exhausted limit
- **WHEN** the system determines the state
- **THEN** the state is available

### Requirement: OpenRouter cannot be reached
When the key check cannot be completed (no answer in time, a network error or an unexpected answer), the
system SHALL treat AI generation as available and SHALL check the key again on a later page view.

#### Scenario: Key check times out
- **GIVEN** the user has a key and OpenRouter does not answer the key check in time
- **WHEN** the user opens the Generate page
- **THEN** the generation form is usable

### Requirement: Key state is remembered for a limited time
The system SHALL remember the state of a key for a limited time instead of asking OpenRouter on every page
view. Saving, replacing or removing the user's own key SHALL take effect on the user's next page view.

#### Scenario: Two page views in a row
- **GIVEN** the user has a key that was just checked
- **WHEN** the user opens the Flashcards page and then the Generate page
- **THEN** OpenRouter is asked about the key at most once

#### Scenario: Key replaced
- **GIVEN** the user's own key was rejected and the user saves a working key
- **WHEN** the user opens the Generate page
- **THEN** AI generation is available

### Requirement: Generation results update the key state
When a generation request is refused by OpenRouter as unauthorized, the system SHALL set the key's state to
rejected; when it is refused for lack of credits, to no credits. A request refused as forbidden SHALL NOT
change the state, because OpenRouter also refuses single texts that way (moderation), and SHALL make the
system check the key again.

#### Scenario: Key revoked after the last check
- **GIVEN** the key was available and has since been revoked
- **WHEN** the user generates flashcards
- **THEN** the page shows that AI generation is not available because the key was rejected

#### Scenario: Credits run out
- **WHEN** a generation request is refused for lack of credits
- **THEN** the key's state becomes no credits and the page shows that AI generation is not available

#### Scenario: Text blocked by moderation
- **WHEN** a generation request is refused as forbidden
- **THEN** the generation fails with the general error and the key's state does not change

### Requirement: The website works without a key
The website and the MCP server SHALL start and serve every page when no OpenRouter key is configured, and
opening the Generate page SHALL NOT end the user's connection. When the application has no key, the system
SHALL write a warning for developers to the startup log.

#### Scenario: Generate page without any key
- **GIVEN** the website runs with no application key and the user has no own key
- **WHEN** the user opens the Generate page from the menu
- **THEN** the page shows that AI generation is not available
- **AND** the user can open the Flashcards page and create a flashcard manually without reloading

#### Scenario: Startup without a key
- **WHEN** the website starts without an application key
- **THEN** the startup log contains a warning that AI generation needs a key

### Requirement: Generate page when AI generation is not available
When AI generation is not available, the Generate page SHALL show the heading "AI generation is not
available", the reason for the user's state, the sentence "You can still create flashcards manually." and
a "Create flashcard manually" button, and SHALL NOT let the user start a generation.

#### Scenario: Not configured
- **GIVEN** the state is not configured
- **WHEN** the user opens the Generate page
- **THEN** the reason is "No OpenRouter API key is set. Add your own key in Account to generate flashcards with AI." with "Account" linking to the Account page

#### Scenario: Own key rejected
- **GIVEN** the state is rejected and the key is the user's own
- **WHEN** the user opens the Generate page
- **THEN** the reason is "OpenRouter rejected your API key. It may be wrong, revoked or expired. Update it in Account."

#### Scenario: Application key rejected
- **GIVEN** the state is rejected and the key is the application's
- **WHEN** the user opens the Generate page
- **THEN** the reason is "OpenRouter rejected the application's API key. You can add your own key in Account."

#### Scenario: Own key without credits
- **GIVEN** the state is no credits and the key is the user's own
- **WHEN** the user opens the Generate page
- **THEN** the reason is "Your OpenRouter API key has no credits left. Add credits on OpenRouter or change the key in Account."

#### Scenario: Application key without credits
- **GIVEN** the state is no credits and the key is the application's
- **WHEN** the user opens the Generate page
- **THEN** the reason is "The application's OpenRouter API key has no credits left. You can add your own key in Account."

#### Scenario: No generation can start
- **GIVEN** AI generation is not available
- **WHEN** the user views the Generate page
- **THEN** the source text form and the Generate Flashcards button cannot be used

### Requirement: Way to manual creation
The "Create flashcard manually" button SHALL open the Flashcards page with the manual-creation dialog
already open.

#### Scenario: From the Generate page
- **GIVEN** AI generation is not available
- **WHEN** the user clicks "Create flashcard manually"
- **THEN** the Flashcards page opens with the manual-creation dialog open and empty

### Requirement: Flashcards page when AI generation is not available
When AI generation is not available, the Flashcards page SHALL show its "Generate More Cards" and "Generate
with AI" buttons disabled, next to the same reason the Generate page shows. When AI generation is
available, both buttons SHALL work as before. The Generate menu item SHALL stay in the menu in every state.

#### Scenario: Buttons disabled
- **GIVEN** AI generation is not available and the user has flashcards
- **WHEN** the user opens the Flashcards page
- **THEN** "Generate More Cards" is disabled and the reason is shown next to it
- **AND** "Add Manual Card" still works

#### Scenario: Empty collection
- **GIVEN** AI generation is not available and the user has no flashcards
- **WHEN** the user opens the Flashcards page
- **THEN** "Generate with AI" is disabled and "Create Manually" still works

#### Scenario: Available
- **GIVEN** AI generation is available
- **WHEN** the user clicks "Generate More Cards"
- **THEN** the Generate page opens

### Requirement: Failed generation shows an error
When a started generation fails before its first flashcard arrived, for a reason other than a rejected key or
missing credits, the system SHALL NOT create placeholder or sample cards. The Generate page SHALL show an error
with "Try Again" and "Create flashcard manually". The error SHALL be "Too many requests to the AI service. Please
try again in a moment." when OpenRouter limited the requests, and "AI generation failed. Please try again."
otherwise.

#### Scenario: OpenRouter unavailable during generation
- **GIVEN** AI generation is available
- **WHEN** the user generates flashcards and OpenRouter answers with a server error
- **THEN** the page shows "AI generation failed. Please try again." with "Try Again" and "Create flashcard manually"
- **AND** no proposals are shown

#### Scenario: Too many requests
- **WHEN** a generation request is refused because of too many requests
- **THEN** the page shows "Too many requests to the AI service. Please try again in a moment."

#### Scenario: Response that cannot be read
- **WHEN** OpenRouter returns a response that does not contain readable flashcards
- **THEN** the page shows "AI generation failed. Please try again." and no proposals

#### Scenario: Try again
- **GIVEN** the page shows a generation error
- **WHEN** the user clicks "Try Again"
- **THEN** the error disappears and the user can start a new generation with the form

#### Scenario: Failure after flashcards arrived
- **GIVEN** 12 of 20 flashcards have arrived
- **WHEN** the AI's answer breaks off
- **THEN** the page keeps the 12 proposals and shows the break-off warning instead of the error
- **AND** no placeholder or sample card is added

### Requirement: Generation is not started without an available key
The system SHALL refuse to start a generation for a user whose AI generation is not available, so that no
caller can obtain proposals without a working key.

#### Scenario: State changed while the page was open
- **GIVEN** the Generate page showed the form and the user's key has since been rejected
- **WHEN** the user starts a generation
- **THEN** no generation runs and the page shows that AI generation is not available

### Requirement: OpenRouter keys are not disclosed
The system SHALL NOT write an OpenRouter key, the user's or the application's, to a page, a log entry, a
trace or an error message. Messages about keys SHALL NOT name configuration settings.

#### Scenario: Rejected key in the log
- **WHEN** OpenRouter rejects a key during a key check or a generation
- **THEN** the log entries and traces of that request do not contain the key

#### Scenario: Message on the page
- **WHEN** the Generate page shows why AI generation is not available
- **THEN** the text contains neither the key nor the name of a configuration setting

### Requirement: Fake AI model in test mode
In the website's test mode (the Test environment, the `TestMode` setting or the `--test-mode` argument), when
the fake-model setting is on, the system SHALL use a fake model that never contacts OpenRouter, treats a key
containing `rejected` as rejected and any other key, or no key, as available, and returns the requested number
of cards one at a time with a short pause between them, each with a front, a back and an example. Outside test
mode the system SHALL ignore the setting and log a warning.

#### Scenario: Local browser tests
- **GIVEN** the website runs in test mode with the fake-model setting on and no real key
- **WHEN** the user generates 5 flashcards
- **THEN** the page shows "Generation completed" and 5 proposals, and no request is sent to OpenRouter

#### Scenario: Cards one at a time
- **GIVEN** the website runs in test mode with the fake-model setting on
- **WHEN** the user generates 5 flashcards
- **THEN** the progress panel shows the flashcards arriving one by one before "Generation completed"

#### Scenario: Rejected key with the fake model
- **GIVEN** the website runs in test mode with the fake-model setting on
- **WHEN** a user saves the key `sk-or-v1-rejected-by-test` on the Account page
- **THEN** the key is not saved because it was rejected, as OpenRouter would reject a made-up key

#### Scenario: Setting outside test mode
- **GIVEN** the fake-model setting is on and the website runs in the Production environment without test mode
- **WHEN** a user generates flashcards
- **THEN** the real key resolution and OpenRouter are used, and the startup log contains a warning that the setting was ignored

### Requirement: CI tests use the real model
The CI pipeline SHALL switch the fake model off for its functional tests, so that they run against
OpenRouter with the key from the pipeline's secret.

#### Scenario: Pull request run
- **WHEN** the pipeline runs the functional tests for a pull request
- **THEN** the website under test uses the pipeline's OpenRouter key and not the fake model

#### Scenario: Expired secret
- **GIVEN** the pipeline's OpenRouter key has expired
- **WHEN** the pipeline runs the generation scenarios
- **THEN** they fail because AI generation is shown as not available
