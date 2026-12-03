Feature: Connected apps
  As a Fiszki user
  I want to see which apps can read my Fiszki data and take that access away
  So that I stay in control of my data

  # Each scenario uses a fresh account: consents live as long as the app runs (spec connected-apps).

  Background:
    Given the application is running

  Scenario: No app is connected yet
    Given I have a new Fiszki account
    And I login with my test user
    When I open the Connected apps page
    Then I should see that no apps are connected

  Scenario: An app I allowed is listed
    Given I have a new Fiszki account
    And the test client is connected to my account
    And I login with my test user
    When I open the Connected apps page
    Then I should see "Fiszki test client" in my connected apps

  Scenario: Cancelling a disconnect keeps the app connected
    Given I have a new Fiszki account
    And the test client is connected to my account
    And I login with my test user
    When I open the Connected apps page
    And I start disconnecting "Fiszki test client"
    And I cancel the disconnect
    Then I should see "Fiszki test client" in my connected apps
    And the test client's refresh token should still work

  Scenario: Disconnecting an app removes it and refuses its refresh token
    Given I have a new Fiszki account
    And the test client is connected to my account
    And I login with my test user
    When I open the Connected apps page
    And I start disconnecting "Fiszki test client"
    And I confirm the disconnect
    Then I should see that no apps are connected
    And the test client's refresh token should be refused
