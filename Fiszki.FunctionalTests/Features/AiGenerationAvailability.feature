Feature: AI generation availability
  As a Fiszki user whose OpenRouter key does not work
  I want to be told why AI generation is not available and still add flashcards by hand
  So that the application never stops me from studying

  # The seeded user rejectedkey@example.com has an own OpenRouter key that is rejected both by the fake model
  # of local runs (the key contains "rejected") and by OpenRouter in CI (the key is made up).
  # Spec ai-generation-availability.

  Background:
    Given the application is running

  @rejectedkey
  Scenario: Without a usable key the Generate page explains why and leads to manual creation
    When I login with my test user
    And I click "Generate" button on navbar
    Then I should see that AI generation is not available
    And the reason should be "OpenRouter rejected your API key. It may be wrong, revoked or expired. Update it in Account."
    And I should not be able to start a generation
    When I click Create flashcard manually
    Then I should see the create card modal
    And the create card form should be blank
    When I enter question "Created without AI"
    And I enter answer "Bez AI"
    And I click Create Card
    Then the create card modal should be closed
    And I should see the flashcard "Created without AI"
    And Generate More Cards should be disabled with the reason "OpenRouter rejected your API key. It may be wrong, revoked or expired. Update it in Account."
