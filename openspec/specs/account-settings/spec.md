# account-settings Specification

## Purpose

Gives a logged-in user one Account page to see their email, keep their own OpenRouter API key for AI
generation and change their password, with the key and the password protected wherever they are stored
or shown.

## Requirements

### Requirement: Account page access
The system SHALL make the `/account` page available only to logged-in users, protected like the other
logged-in pages. The page SHALL show only the current user's data.

#### Scenario: Visitor
- **WHEN** a visitor who is not logged in opens `/account`
- **THEN** the page is not shown, consistent with the other protected pages

#### Scenario: Logged-in user
- **WHEN** a logged-in user opens `/account`
- **THEN** the page shows the user's email, an "OpenRouter API key" section and a "Change password" section

### Requirement: Email is read-only
The Account page SHALL show the user's email as it was registered and SHALL NOT offer a way to change it.

#### Scenario: Email shown
- **GIVEN** the user registered as `user@example.com`
- **WHEN** the user opens the Account page
- **THEN** the page shows `user@example.com` and no field or button to change it

### Requirement: Own key section shows the saved key and its state
Without a saved key the section SHALL say "You have not saved a personal OpenRouter API key." With a saved
key it SHALL show the key only as `sk-or-v1-...` followed by its last four characters, its state ("Working",
"Rejected by OpenRouter", "No credits left" or "Could not be checked"), and Replace and Remove actions.

#### Scenario: No key saved
- **GIVEN** the user has no own key
- **WHEN** the user opens the Account page
- **THEN** the section says "You have not saved a personal OpenRouter API key." and offers a field to add one

#### Scenario: Saved working key
- **GIVEN** the user saved a key ending in `ab12` that OpenRouter accepts
- **WHEN** the user opens the Account page
- **THEN** the section shows `sk-or-v1-...ab12` with the state "Working" and the Replace and Remove actions

### Requirement: A key is checked before it is saved
When the user saves a key, the system SHALL remove spaces around it, refuse an empty value or one longer
than 200 characters, and check it with OpenRouter. A key OpenRouter rejects SHALL NOT be saved. Saving
SHALL replace any key saved before.

#### Scenario: Rejected key
- **WHEN** the user saves a key that OpenRouter rejects as unauthorized
- **THEN** the key is not saved and the page shows "OpenRouter rejected this key. Check that you copied it whole."

#### Scenario: Working key
- **WHEN** the user saves a key that OpenRouter accepts
- **THEN** the key is saved and the page shows "Saved. AI generation now uses your key."

#### Scenario: Key without credits
- **WHEN** the user saves a key whose spending limit has nothing left
- **THEN** the key is saved and the page shows "Saved. This key has no credits left, so AI generation will not work until you add credits."

#### Scenario: OpenRouter cannot be reached
- **WHEN** the user saves a key and OpenRouter does not answer the check in time
- **THEN** the key is saved and the page shows "Saved, but OpenRouter could not be reached to check the key."

#### Scenario: Empty value
- **WHEN** the user saves an empty value or only spaces
- **THEN** nothing is saved and the page shows "Enter a key."

#### Scenario: Pasted with spaces
- **WHEN** the user saves a working key with a space and a line break around it
- **THEN** the key is saved without them

### Requirement: Removing the own key
The Remove action SHALL ask for confirmation. On confirmation the system SHALL delete the saved key; from then
on the user's AI generation uses the application's key, if there is one. Cancel SHALL change nothing.

#### Scenario: Confirm removal
- **GIVEN** the user saved a key and the application has a working key
- **WHEN** the user removes the key and confirms
- **THEN** the section says "You have not saved a personal OpenRouter API key." and AI generation uses the application's key

#### Scenario: Cancel removal
- **WHEN** the user chooses Remove and cancels
- **THEN** the key stays saved

### Requirement: The key is never shown in full again
After a key is saved, the system SHALL NOT show the full key on any page, including the Account page's own
field, which SHALL be empty after saving.

#### Scenario: After saving
- **WHEN** the user saves a key
- **THEN** the field is empty and the page contains only the shortened form of the key

### Requirement: The key is stored encrypted
The system SHALL store a user's key only in encrypted form, with an encryption key kept in the application's
configuration and not in the database, so that a copy of the database alone does not reveal any user's key.
An encrypted key SHALL be readable only for the user it was saved for.

#### Scenario: Database copy
- **GIVEN** a user saved a key
- **WHEN** someone reads the users table without the application's encryption key
- **THEN** the key cannot be recovered from what is stored

#### Scenario: Value moved to another user
- **GIVEN** the encrypted value of one user's key is copied to another user's row
- **WHEN** the other user generates flashcards
- **THEN** the value cannot be read and the other user is treated as having no own key

### Requirement: Saving a key needs the encryption key
Outside Development and test mode, when the application has no valid encryption key, the website SHALL keep
working, the section SHALL say "Saving a personal OpenRouter API key is currently unavailable." and offer no
way to save one, every user SHALL be treated as having no own key, and the startup log SHALL say why.
Password change SHALL keep working.

#### Scenario: Encryption key not configured
- **GIVEN** the website runs in the Production environment without an encryption key
- **WHEN** a user opens the Account page
- **THEN** the section says "Saving a personal OpenRouter API key is currently unavailable." and the Change password section works

#### Scenario: Encryption key not usable
- **GIVEN** the configured encryption key is not 32 bytes encoded in base64
- **WHEN** the website starts in the Production environment
- **THEN** it starts, saving a personal key is unavailable and the startup log says that the encryption key is not usable

### Requirement: Temporary encryption key in Development and test mode
In the Development environment and in test mode, when no encryption key is configured, the system SHALL
encrypt user keys with a temporary key that lasts as long as the process. Keys saved with it SHALL be treated
as no longer readable after a restart.

#### Scenario: Browser test run
- **GIVEN** the website runs in test mode without a configured encryption key
- **WHEN** a user saves a working key
- **THEN** the key is saved and used for AI generation until the website stops

#### Scenario: Restart in Development
- **GIVEN** a user saved a key in Development without a configured encryption key
- **WHEN** the website restarts and the user opens the Account page
- **THEN** the section says "Your saved key can no longer be read. Please enter it again."

### Requirement: A saved key that can no longer be read
When a saved key cannot be decrypted, for example after the encryption key was replaced, the system SHALL treat
the user as having no own key, and the section SHALL say "Your saved key can no longer be read. Please enter it
again." and offer to save a new key.

#### Scenario: Encryption key replaced
- **GIVEN** a user saved a key and the application's encryption key was later replaced
- **WHEN** the user opens the Account page
- **THEN** the section says "Your saved key can no longer be read. Please enter it again."
- **AND** AI generation for that user uses the application's key, if there is one

### Requirement: Change password
The Change password section SHALL have the fields Current password, New password and Confirm new password and a
"Change password" button. On success the system SHALL store the new password, keep the user logged in and show
"Your password has been changed." From then on only the new password SHALL sign the user in.

#### Scenario: Successful change
- **WHEN** the user enters the correct current password and a valid new password twice and clicks "Change password"
- **THEN** the page shows "Your password has been changed." and the user is still logged in
- **AND** signing in later works with the new password and fails with the old one

#### Scenario: Fields cleared
- **WHEN** a password change succeeds or fails
- **THEN** all three password fields are empty

#### Scenario: Other open tab
- **GIVEN** the user is also logged in in another browser tab
- **WHEN** the user changes the password
- **THEN** the other tab stays logged in until it is reloaded or closed

### Requirement: Current password is required
The system SHALL change the password only when the current password is correct. A wrong current password SHALL
show "The current password is incorrect." and change nothing.

#### Scenario: Wrong current password
- **WHEN** the user enters a wrong current password and a valid new password
- **THEN** the page shows "The current password is incorrect." and the password stays the same

### Requirement: Rules for the new password
The new password SHALL follow the registration rules (3 to 128 characters, at least one digit), SHALL match
its confirmation and SHALL differ from the current password. The passwords SHALL be used exactly as typed,
without removing spaces. A refused new password SHALL change nothing.

#### Scenario: Too short
- **WHEN** the user enters a new password of 2 characters
- **THEN** the change is refused with the registration rule that failed

#### Scenario: No digit
- **WHEN** the user enters a new password without a digit
- **THEN** the change is refused with the registration rule that failed

#### Scenario: Confirmation differs
- **WHEN** the new password and its confirmation differ
- **THEN** the page shows "Passwords don't match." and nothing changes

#### Scenario: Same as the current one
- **WHEN** the new password equals the current password
- **THEN** the page shows "The new password must be different from the current one." and nothing changes

#### Scenario: Spaces kept
- **WHEN** the user changes the password to `new pass1 ` with a trailing space
- **THEN** signing in works with `new pass1 ` and fails with `new pass1`

### Requirement: Disconnecting connected apps on password change
The Change password section SHALL have the checkbox "Also disconnect all connected apps", checked by default.
When it is checked and the change succeeds, the system SHALL disconnect every app connected to the user's
account, as the Disconnect action of the Connected apps page does, and say how many apps it disconnected.

#### Scenario: Checked
- **GIVEN** the user has two connected apps
- **WHEN** the user changes the password with the checkbox checked
- **THEN** the page shows "Your password has been changed. 2 connected apps were disconnected."
- **AND** the Connected apps page shows "No apps are connected to your account."

#### Scenario: Unchecked
- **GIVEN** the user has a connected app
- **WHEN** the user unchecks the checkbox and changes the password
- **THEN** the page shows "Your password has been changed." and the app stays connected

#### Scenario: Change refused
- **WHEN** the password change is refused, for example because the current password is wrong
- **THEN** no app is disconnected

#### Scenario: Disconnecting fails
- **GIVEN** the password change succeeded and disconnecting the apps fails
- **WHEN** the page reports the result
- **THEN** it shows "Your password has been changed, but the connected apps could not be disconnected. Disconnect them on the Connected apps page."

### Requirement: Passwords are not disclosed
The system SHALL NOT write the current or the new password to a page after submitting, a log entry, a trace or
an error message.

#### Scenario: Password change in the trace
- **WHEN** a user changes the password
- **THEN** no log entry or trace contains the current or the new password
