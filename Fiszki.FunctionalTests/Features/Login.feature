Feature: Login
  As a visitor
  I want to see clear login form behavior
  So that I understand when I can submit

  Background:
    Given the application is running

  Scenario: Login button disabled when fields empty
    Given I am on the Login page
    Then the Login button should be disabled

  Scenario: Login button enabled when both fields filled
    Given I am on the Login page
    When I enter email "user@example.com"
    And I enter password "SomePassword123!"
    Then the Login button should be enabled

  # A fresh email per run, so no seeded user is ever blocked (spec login-throttling).
  Scenario: Too many failed sign-in attempts block the email
    Given I am on the Login page
    When I fail to log in 5 times with a new email
    And I try to log in once more with that email
    Then I should see the sign-in blocked message "Too many failed sign-in attempts. Try again in 15 minutes."
