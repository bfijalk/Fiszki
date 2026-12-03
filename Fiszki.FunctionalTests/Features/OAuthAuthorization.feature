Feature: Connecting an app with OAuth
  As a Fiszki user
  I want an AI app to reach my Fiszki data only after I sign in and allow it
  So that no app can read my data without my consent

  # The test client is pre-registered in the Development and Test configuration with the loopback
  # redirect http://127.0.0.1/callback; the test observes the request to it (spec oauth-authorization).

  Background:
    Given the application is running

  Scenario: Connecting the test client gives it a code it can exchange for a token
    Given I have a new Fiszki account
    When the test client starts an authorization
    Then I should see the app sign-in page
    When I sign in to connect the app with my test user
    Then I should see the consent page for "Fiszki test client"
    When I allow the app
    Then the test client should receive a code
    And the test client can exchange the code for an access token

  Scenario: Logging into the website does not skip the sign-in for an app
    Given I login with my test user
    And I should be redirected to the Flashcards page
    When the test client starts an authorization
    Then I should see the app sign-in page

  Scenario: Signing in for an app does not log into the website
    When the test client starts an authorization
    And I sign in to connect the app with my test user
    And I open the Fiszki website
    Then I should see a nav link "Login"
