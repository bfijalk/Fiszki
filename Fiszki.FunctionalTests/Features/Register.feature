Feature: Register
  As a prospective user
  I want to be informed about mistakes
  So that I can correct them easily

  Background:
    Given the application is running

  Scenario: Password mismatch shows message
    Given I am on the Register page
    When I enter register email "newuser@example.com"
    And I enter register password "Secret123!"
    And I enter register confirm password "Different123!"
    Then I should see password mismatch message

  # The page is sent as finished HTML and connects to the server afterwards; anything typed before
  # that would be lost, so the form stays disabled until the page is ready (spec user-registration).
  # The slow connection makes that gap last about 3 seconds on every run.
  Scenario: Typing right after the page becomes ready creates the account
    Given the Register page connects to the server slowly
    When I open the Register page directly
    Then the register form should be disabled
    When I register a new account as soon as the form is enabled
    Then I should be logged in on the home page

