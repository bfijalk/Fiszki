Feature: Account
  As a Fiszki user
  I want to see my account data, keep my own OpenRouter key and change my password
  So that I stay in control of my account

  # Each scenario uses a fresh account, so the seeded users keep their passwords and keys (spec account-settings).

  Background:
    Given the application is running

  Scenario: The email is shown and cannot be changed
    Given I have a new Fiszki account
    And I login with my test user
    When I open the Account page
    Then I should see my email on the Account page
    And I should not be able to change my email

  # The fake model of local runs rejects keys containing "rejected"; OpenRouter in CI rejects any made-up key.
  Scenario: A key that OpenRouter rejects is not saved
    Given I have a new Fiszki account
    And I login with my test user
    When I open the Account page
    And I save the OpenRouter key "sk-or-v1-rejected-by-test"
    Then I should see the key message "OpenRouter rejected this key. Check that you copied it whole."
    And I should see that I have not saved a personal OpenRouter key

  Scenario: Changing the password
    Given I have a new Fiszki account
    And I login with my test user
    When I open the Account page
    And I change my password to "Changed456"
    Then I should see the password message "Your password has been changed."
    And the password fields should be empty
    When I log out
    Then I cannot log in with the password "Secret123"
    And I can log in with the password "Changed456"

  Scenario: A wrong current password changes nothing
    Given I have a new Fiszki account
    And I login with my test user
    When I open the Account page
    And I change my password from "Wrong999" to "Changed456"
    Then I should see the password message "The current password is incorrect."
    And the password fields should be empty
    When I log out
    Then I can log in with the password "Secret123"

  Scenario: The new password must be confirmed
    Given I have a new Fiszki account
    And I login with my test user
    When I open the Account page
    And I change my password to "Changed456" confirmed as "Changed457"
    Then I should see the password message "Passwords don't match."

  Scenario: Changing the password disconnects the connected apps
    Given I have a new Fiszki account
    And the test client is connected to my account
    And I login with my test user
    When I open the Account page
    And I change my password to "Changed456"
    Then I should see the password message "Your password has been changed. 1 connected app was disconnected."
    When I open the Connected apps page
    Then I should see that no apps are connected
    And the test client's refresh token should be refused

  Scenario: Keeping the connected apps when changing the password
    Given I have a new Fiszki account
    And the test client is connected to my account
    And I login with my test user
    When I open the Account page
    And I choose to keep my connected apps
    And I change my password to "Changed456"
    Then I should see the password message "Your password has been changed."
    When I open the Connected apps page
    Then I should see "Fiszki test client" in my connected apps
