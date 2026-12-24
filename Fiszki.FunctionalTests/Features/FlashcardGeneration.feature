Feature: Flashcard Generation Validation
  As a logged-in user
  I want to generate flashcards and see them appear on the generation page
  So that I can verify the AI generation process works correctly

  Background:
    Given the application is running

  Scenario: Generate flashcards and validate they appear on generation page
    When I login with my test user
    When I click "Generate" button on navbar
    When I enter the sample source text
    And I set maximum cards to 5
    And I click Generate Flashcards
    Then I should see the "Generation completed" message
    And I should see generated flashcards on the page
    And I should see the correct flashcard count displayed
    And the generated flashcards should contain expected content
    When I click Accept All
    Then all flashcards should be selected
    And the Save Selected button should be enabled

  # Change refresh-generate-page-with-live-progress, task 4.5 (spec ai-flashcard-generation).

  Scenario: The progress counts the flashcards before the generation completes
    When I login with my test user
    When I click "Generate" button on navbar
    When I enter the sample source text
    And I set maximum cards to 5
    And I start generating flashcards
    Then I should see the progress count while the flashcards arrive
    When the generation ends
    Then I should see the "Generation completed" message
    And the generated flashcards should contain expected content

  Scenario: Selecting a single proposal
    When I login with my test user
    When I click "Generate" button on navbar
    When I enter the sample source text
    And I set maximum cards to 5
    And I click Generate Flashcards
    Then no generated flashcard should be selected
    When I select 1 generated flashcard
    Then 1 generated flashcard should be selected

  Scenario: Cancel keeps the flashcards that arrived
    When I login with my test user
    When I click "Generate" button on navbar
    When I enter the sample source text
    And I set maximum cards to 20
    And I start generating flashcards
    And at least 2 generated flashcards have arrived
    And I cancel the generation
    Then I should see the "Generation canceled" message
    And at least 2 generated flashcards should stay on the page
    And no more generated flashcards should arrive

  # Change refresh-generate-page-with-live-progress, task 5.4 (spec ai-flashcard-generation, "Confirmation before
  # unsaved work is lost", "Leaving the website with unsaved work").

  Scenario: Leaving during a generation asks first and stops it
    When I login with my test user
    When I click "Generate" button on navbar
    When I enter the sample source text
    And I set maximum cards to 20
    And I start generating flashcards
    And at least 1 generated flashcards have arrived
    And I click "Flashcards" button on navbar
    Then I should be asked "Generation is still running"
    When I choose "Leave page"
    Then the "Flashcards" page should be open

  Scenario: Staying keeps the selected proposals
    When I login with my test user
    When I click "Generate" button on navbar
    When I enter the sample source text
    And I set maximum cards to 5
    And I click Generate Flashcards
    And I select 2 generated flashcards
    And I click "Leaderboard" button on navbar
    Then I should be asked "You have 2 selected flashcards that are not saved. If you leave, they will be lost."
    When I choose "Stay"
    Then I should still be on the Generate page with 2 selected flashcards

  Scenario: No confirmation without selected proposals
    When I login with my test user
    When I click "Generate" button on navbar
    When I enter the sample source text
    And I set maximum cards to 5
    And I click Generate Flashcards
    And I click "Leaderboard" button on navbar
    Then no confirmation should be asked
    And the "Leaderboard" page should be open

  Scenario: Logout with selected proposals asks first
    When I login with my test user
    When I click "Generate" button on navbar
    When I enter the sample source text
    And I set maximum cards to 5
    And I click Generate Flashcards
    And I select 1 generated flashcard
    And I click "Logout" button on navbar
    Then I should be asked "You have 1 selected flashcard that is not saved. If you leave, it will be lost."
    When I choose "Stay"
    Then I should still be logged in
    And I should still be on the Generate page with 1 selected flashcard

  Scenario: The browser asks before a reload with selected proposals
    When I login with my test user
    When I click "Generate" button on navbar
    When I enter the sample source text
    And I set maximum cards to 5
    And I click Generate Flashcards
    And I select 1 generated flashcard
    And I reload the page
    Then the browser should have asked before reloading
