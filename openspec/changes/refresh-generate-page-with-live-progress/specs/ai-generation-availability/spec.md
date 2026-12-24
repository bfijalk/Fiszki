# Spec Delta

## MODIFIED Requirements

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
