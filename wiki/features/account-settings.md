---
title: Account settings
type: feature
summary: The Account page (/account) of a logged-in user: the read-only email, saving, checking, showing and removing their own OpenRouter API key and how it is encrypted, and changing the password with the shared failed-attempt limit and the option to disconnect all connected apps.
tags: [account, account-page, profile, settings, user-settings, email, openrouter, api-key, own-key, personal-key, byok, encryption, aes-gcm, encryption-key, password, password-change, change-password, connected-apps, disconnect, logging]
sources:
  - openspec/specs/account-settings/spec.md
  - Fiszki.FunctionalTests/Features/Account.feature
  - Fiszki.FunctionalTests/Steps/AccountSteps.cs
  - Components/Pages/Account.razor
  - Components/Layout/NavMenu.razor
  - Fiszki.Services/Interfaces/IUserOpenRouterKeyService.cs
  - Fiszki.Services/Services/UserOpenRouterKeyService.cs
  - Fiszki.Services/Models/Account/OwnOpenRouterKey.cs
  - Fiszki.Services/Interfaces/IUserSecretProtector.cs
  - Fiszki.Services/Services/UserSecretProtector.cs
  - Fiszki.Services/Services/UserKeyProtection.cs
  - Fiszki.Services/Models/Account/UserKeyProtectionStatus.cs
  - Fiszki.Services/Interfaces/IUserService.cs
  - Fiszki.Services/Services/UserService.cs
  - Fiszki.Services/Commands/ChangePasswordCommand.cs
  - Fiszki.Services/Validation/ChangePasswordCommandValidator.cs
  - Fiszki.Services/Validation/PasswordRules.cs
  - Fiszki.Services/Exceptions/InvalidCurrentPasswordException.cs
  - OAuth/ConnectedApps/ConnectedAppsService.cs
  - AiGeneration/AiGenerationStartup.cs
  - Fiszki.Database/Entities/User.cs
  - Fiszki.Tests/Services/UserOpenRouterKeyServiceTests.cs
  - Fiszki.Tests/Services/UserSecretProtectorTests.cs
  - Fiszki.Tests/Services/UserKeyProtectionTests.cs
  - Fiszki.Tests/Services/PasswordChangeTests.cs
  - Fiszki.Tests/Integration/OAuth/ConnectedAppsServiceTests.cs
  - Fiszki.Tests/Integration/Observability/AccountTracingTests.cs
  - README.md
  - Fiszki.Tests/Integration/Observability/LogPrivacyTests.cs
verified_commit: 859cc487957c2cc27606ce0b341d90bef811a48e
confidence: high
---

# Account settings

## Summary

A logged-in user opens **Account** in the menu (`/account`). The page shows their email (read-only), lets them
keep **their own OpenRouter API key** for AI generation and **change their password**. The own key takes
precedence over the application's key, see [[ai-generation-availability]]. Added by change
`add-account-panel-and-ai-availability` (archived on 2026-12-22); before it the application never changed a user
after registration.

## Business rules

For analysts. Each rule says how it is backed: **Gherkin** (a `.feature` scenario), **unit test**,
**integration test**, **OpenSpec** or **code only**.

### Page

1. **Login is required.** `/account` is protected like the other logged-in pages and shows only the current
   user's data; the menu item "Account" sits after "Connected apps", see [[site-navigation]]. Backed by:
   OpenSpec (`openspec/specs/account-settings/spec.md`, requirement "Account page access"); code
   (`Components/Pages/Account.razor` `OnInitializedAsync`).
2. **The email is read-only.** It is shown as registered, with no field or button to change it. Backed by:
   Gherkin (`Fiszki.FunctionalTests/Features/Account.feature`, scenario "The email is shown and cannot be changed").

### Own OpenRouter key

3. **What the section shows.** Without a key: "You have not saved a personal OpenRouter API key." With a key:
   `sk-or-v1-...` followed by its last four characters, its state ("Working", "Rejected by OpenRouter", "No
   credits left" or "Could not be checked"), and Replace and Remove. Backed by: OpenSpec (requirement "Own key
   section shows the saved key and its state"); unit test
   (`Fiszki.Tests/Services/UserOpenRouterKeyServiceTests.cs` `Get_WithSavedKey_ShowsLastFourAndState`); code
   (`Components/Pages/Account.razor` `StateText`).
4. **A key is checked before it is saved.** Spaces and line breaks around it are removed; an empty value gives
   "Enter a key.", one longer than 200 characters "The key is too long: at most 200 characters.". The key is then
   checked with OpenRouter right away (not from the remembered state):

   | Answer | Saved? | Message |
   |---|---|---|
   | rejected | no | OpenRouter rejected this key. Check that you copied it whole. |
   | accepted | yes | Saved. AI generation now uses your key. |
   | no credits | yes | Saved. This key has no credits left, so AI generation will not work until you add credits. |
   | no answer | yes | Saved, but OpenRouter could not be reached to check the key. |

   Saving replaces any earlier key; a rejected key leaves the earlier key in place. Backed by: Gherkin for the
   rejected key (`Fiszki.FunctionalTests/Features/Account.feature`,
   scenario "A key that OpenRouter rejects is not saved"); unit tests (`Fiszki.Tests/Services/UserOpenRouterKeyServiceTests.cs`
   `AcceptedKeys_AreSavedEncrypted`, `RejectedKey_IsNotSaved`, `RejectedKey_KeepsTheEarlierKey`,
   `SpacesAndLineBreaksAround_AreRemoved`, `LengthLimit_Is200Characters`); code
   (`Components/Pages/Account.razor` `MessageFor`).
5. **Remove asks for confirmation.** On confirmation the key is deleted and AI generation uses the application's
   key, if there is one; Cancel changes nothing. Backed by: OpenSpec (requirement "Removing the own key"); unit
   test (`Fiszki.Tests/Services/UserOpenRouterKeyServiceTests.cs` `Remove_DeletesTheKey`).
6. **The full key is never shown again.** The field is a password field and is emptied after every save
   attempt; only the shortened form is shown. Backed by: Gherkin (`Fiszki.FunctionalTests/Features/Account.feature`,
   scenario "A key that OpenRouter rejects is not saved", which checks the empty field); code
   (`Components/Pages/Account.razor` `SaveKey`).
7. **The key is stored encrypted.** AES-256-GCM with a key from the application's configuration
   (`OpenRouter:UserKeyEncryptionKey`, 32 bytes in base64), so a copy of the database alone does not reveal it.
   The user id is part of the authenticated data, so a value copied to another user's row cannot be read. Backed
   by: unit tests (`Fiszki.Tests/Services/UserSecretProtectorTests.cs` `StoredValue_DoesNotRevealTheSecret`,
   `AnotherUser_CannotReadTheValue`, `AnotherEncryptionKey_CannotReadTheValue`).
8. **Without a usable encryption key** (outside Development and test mode) the website runs, the section says
   "Saving a personal OpenRouter API key is currently unavailable.", every user counts as having no own key, and
   the startup log names the problem; password change still works. In Development and test mode a missing key is
   replaced by a temporary one for the life of the process. Backed by: unit tests
   (`Fiszki.Tests/Services/UserKeyProtectionTests.cs` `MissingKey_InProduction_IsUnavailable`,
   `MissingKey_InDevelopmentOrTestMode_UsesATemporaryKey`, `UnusableConfiguredKey_IsUnavailableEvenInDevelopment`);
   OpenSpec (requirements "Saving a key needs the encryption key" and "Temporary encryption key in Development and
   test mode").
9. **A saved key that can no longer be read** (for example after the encryption key was replaced, or a restart
   with a temporary key) counts as no own key, and the section says "Your saved key can no longer be read. Please
   enter it again.". Backed by: unit test (`Fiszki.Tests/Services/UserOpenRouterKeyServiceTests.cs`
   `Get_WithKeyThatCannotBeRead_SaysSo`); OpenSpec (requirement "A saved key that can no longer be read").

### Password change

10. **Current password, new password, confirmation.** On success the page says "Your password has been changed.",
    the user stays logged in and only the new password signs in from then on; all three fields are emptied after
    every attempt. Backed by: Gherkin (`Fiszki.FunctionalTests/Features/Account.feature`,
    scenario "Changing the password"); unit test (`Fiszki.Tests/Services/PasswordChangeTests.cs` `SuccessfulChange_StoresTheNewPassword`).
11. **The current password must be right.** Otherwise "The current password is incorrect." and nothing changes.
    A wrong current password counts toward the same per-email failed-attempt limit as signing in; while the email
    is blocked the change is refused with the blocking message, and a correct current password clears the count.
    See [[login-throttling]]. Backed by: Gherkin (scenario "A wrong current password changes nothing"); unit tests
    (`Fiszki.Tests/Services/PasswordChangeTests.cs` `WrongCurrentPassword_CountsTowardTheSignInLimit`,
    `WhileBlocked_EvenTheCorrectCurrentPasswordIsRefused`, `CorrectCurrentPassword_ClearsTheCount`).
12. **New password rules.** The registration rules (3 to 128 characters, at least one digit), the confirmation
    must match ("Passwords don't match."), and it must differ from the current one ("The new password must be
    different from the current one."). Passwords are used exactly as typed, spaces included. A refused new
    password is checked before the current one, so it never counts as a failed attempt. Backed by: Gherkin for
    the confirmation (scenario "The new password must be confirmed"); unit tests
    (`Fiszki.Tests/Services/PasswordChangeTests.cs` `NewPasswordBreakingARegistrationRule_IsRefused`,
    `NewPasswordEqualToTheCurrentOne_IsRefused`, `Spaces_AreKeptAsTyped`, `RefusedNewPassword_IsNotCounted`).
    See [[credential-rules]].
13. **"Also disconnect all connected apps"**, checked by default. After a successful change it disconnects every
    app connected to the account, as Disconnect on the Connected apps page does, and the message says how many:
    "Your password has been changed. 1 connected app was disconnected." (or "N connected apps were
    disconnected."); with no connected app only "Your password has been changed.". Unchecked, the apps stay. If
    disconnecting fails, the password stays changed and the page says "Your password has been changed, but the
    connected apps could not be disconnected. Disconnect them on the Connected apps page.". A refused change
    disconnects nothing. Backed by: Gherkin (scenarios "Changing the password disconnects the connected apps" and
    "Keeping the connected apps when changing the password"); integration test
    (`Fiszki.Tests/Integration/OAuth/ConnectedAppsServiceTests.cs` `DisconnectAll_RevokesEveryAppOfTheUser_AndNoneOfAnotherUser`).
14. **Other open tabs stay logged in** until they are reloaded or closed, because a website session lives in the
    browser connection (see [[authentication-session]]). Backed by: OpenSpec (requirement "Change password",
    scenario "Other open tab"); code only (no registry of sessions exists).

### Secrets

15. **No key or password is written to a log entry or a trace.** The page's actions are logged by account id
    only: `OwnKeySaved` (with the key's state), `OwnKeyRefused` (with the reason), `OwnKeyRemoved`,
    `OwnKeyUnreadable`, `PasswordChanged` and `PasswordChangeRefused`, and an unexpected failure as
    `PageActionFailed` (see [[application-logging]]). Backed by: integration tests
    (`Fiszki.Tests/Integration/Observability/AccountTracingTests.cs` `SavingAKey_LeavesItInNoSpan`,
    `ChangingThePassword_LeavesNeitherPasswordInAnySpan`, `Fiszki.Tests/Integration/Observability/LogPrivacyTests.cs`
    `NoSecretValueUserContentOrFullAddress_ReachesTheExportedLogs`); OpenSpec (requirement "Passwords are not disclosed").

## User flow

1. The user clicks **Account** in the menu.
2. To use their own key: they paste it into the field and click **Save key**; the message says whether it was
   saved and the section shows `sk-or-v1-...` with the last four characters and the state. **Replace** opens the
   field again; **Remove** asks for confirmation.
3. To change the password: they type the current password, the new one twice, keep or clear **Also disconnect
   all connected apps** and click **Change password**.

## Implementation

For developers. Layers and wiring: [[application-layers]].

- **UI:** `Components/Pages/Account.razor` (`[Authorize]`, route `/account`): `OnInitializedAsync` loads the email
  (`IUserService.GetByIdAsync`) and the key view; `SaveKey`, `ConfirmRemove`, `ChangePassword` and
  `ChangePasswordAndDisconnectAsync` do the work; `MessageFor` and `StateText` hold the texts. Test selectors:
  `account-email`, `own-key-input`, `save-own-key-button`, `own-key-message`, `own-key-none`, `own-key-masked`,
  `own-key-state`, `current-password-input`, `new-password-input`, `confirm-password-input`,
  `disconnect-apps-checkbox`, `change-password-button`, `password-message`.
- **Own key service:** `Fiszki.Services/Services/UserOpenRouterKeyService.cs` `GetAsync`, `SaveAsync`
  (trim, length, `IAiGenerationAvailability.CheckKeyNowAsync`, encrypt, store with the last four and
  `UpdatedAt`), `RemoveAsync`. Outcomes: `Fiszki.Services/Models/Account/OwnOpenRouterKey.cs` `SaveOwnKeyOutcome`.
- **Encryption:** `Fiszki.Services/Services/UserSecretProtector.cs` `Protect`, `TryUnprotect`: stored value is the
  base64 of version byte, 12-byte nonce, ciphertext and 16-byte tag; the version and user id are the associated
  data. The key is loaded once at startup by `Fiszki.Services/Services/UserKeyProtection.cs` `Load` (configured
  and valid; invalid; missing with a temporary key in Development and test mode; missing elsewhere), and the
  website logs the outcome (`AiGeneration/AiGenerationStartup.cs` `LogAiGenerationSetup`).
- **Password change:** `Fiszki.Services/Services/UserService.cs` `ChangePasswordAsync`, in this order: validate
  (`Fiszki.Services/Validation/ChangePasswordCommandValidator.cs`, sharing
  `Fiszki.Services/Validation/PasswordRules.cs` `FiszkiPassword` with registration), refuse a blocked email,
  verify the current password with BCrypt (`InvalidCurrentPasswordException` and a counted failure when wrong),
  hash the new one (work factor 12), set `UpdatedAt`, reset the count.
  `Fiszki.Services/Commands/ChangePasswordCommand.cs` never shows the passwords in `ToString`.
- **Disconnecting apps:** `OAuth/ConnectedApps/ConnectedAppsService.cs` `DisconnectAllAsync`, called by the page
  only after the password changed, because `Fiszki.Services` cannot use the OAuth code of the website.
- **Data:** two nullable columns on `users`, see [[user-entity]].

### Test coverage

- **Gherkin** `Fiszki.FunctionalTests/Features/Account.feature`: seven scenarios, each on a fresh account (steps in
  `Fiszki.FunctionalTests/Steps/AccountSteps.cs`), so the seeded users keep their passwords. The rejected-key
  scenario behaves the same with the fake model and with the real OpenRouter.
- **Unit tests** for the key service, the encryption, the key loading and the password change (files in
  `sources`).
- **Not covered by Gherkin:** saving a working key, Remove, the unreadable and unavailable states. They are
  covered by unit tests only, because CI would need a second real key.

## Dependencies and side effects

- The own key changes which key AI generation uses and its state, see [[ai-generation-availability]].
- A password change can revoke every OAuth consent and refresh token of the user, see [[connected-apps]].
- Writes `users` (password hash, encrypted key, last four, `UpdatedAt`), see [[user-entity]].
- The key columns are part of the schema (`docs/migrations/20261223132210_InitialCreate.sql`, see [[database]]), and
  `OpenRouter:UserKeyEncryptionKey` must be set for the deployed website; `README.md` explains the setting. The columns
  first came with change `add-account-panel-and-ai-availability` as a PostgreSQL migration of their own.

## Related

- [[database]]
- [[ai-generation-availability]]
- [[connected-apps]]
- [[credential-rules]]
- [[login-throttling]]
- [[user-entity]]
- [[site-navigation]]
- [[authentication-session]]
- [[openrouter-integration]]
- [[ai-flashcard-generation]]
