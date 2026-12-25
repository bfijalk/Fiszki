# Spec Delta

## MODIFIED Requirements

### Requirement: AI generation is logged
The website SHALL log a generation refused because AI is unavailable (Warning, with the availability state), and
a generation queued, completed and cancelled (Information) with the job id, the account id, the length of the
source text, whose key is used, the number of proposals and the duration. It SHALL log a failure by its kind, at
Warning for an expected one and at Error otherwise, with the number of proposals that arrived before it, and
saved proposals with their count.

#### Scenario: Generation completed
- **WHEN** a user generates flashcards and the generation completes
- **THEN** Information events are logged when the job is queued and when it completes, with the job id, the
  account id, the source text's length, the number of proposals and the duration, and without the source text

#### Scenario: Key rejected during generation
- **WHEN** OpenRouter rejects the key used for a generation
- **THEN** a Warning is logged with the job id and the failure kind, without a stack trace

#### Scenario: Unexpected failure
- **WHEN** a generation fails for a reason that is not a known refusal
- **THEN** an Error is logged with the job id, the failure kind and the exception

#### Scenario: Proposals saved
- **WHEN** a user saves the proposals they accepted
- **THEN** an Information event is logged with the account id and the number of flashcards saved

#### Scenario: Generation cancelled
- **WHEN** a user cancels a generation after 2 flashcards arrived
- **THEN** an Information event is logged with the job id, the account id, 2 proposals and the duration, and without the text of the proposals

#### Scenario: Answer breaks off
- **WHEN** the AI's answer breaks off after 12 flashcards arrived
- **THEN** the failure is logged by its kind with the job id and 12 proposals, and without the text of the answer

## ADDED Requirements

### Requirement: Streamed flashcards are not logged above Debug
While a generation streams its answer, the website SHALL NOT log the single flashcards or the parts of the answer
as they arrive above the Debug level, and SHALL NOT log their text at any level.

#### Scenario: Flashcards arriving
- **WHEN** a generation streams 20 flashcards
- **THEN** no Information record is written for the single flashcards as they arrive, and no record contains their text
