# Test Selectors Documentation

This document describes all `data-testid` attributes added to the Fiszki application for automated UI testing with Playwright, Cypress, or similar frameworks.

## Overview

All interactive elements in the application now have `data-testid` attributes that make them easy to locate in automated tests. These selectors are stable and won't change with UI styling updates.

## How to Use

In Playwright:
```csharp
await Page.GetByTestId("login-button").ClickAsync();
```

In JavaScript/TypeScript (Playwright or Cypress):
```javascript
await page.getByTestId('login-button').click();
// or with Cypress:
cy.get('[data-testid="login-button"]').click();
```

---

## Login Page (`/login`)

### Form Fields
- `email-input` - Email input field
- `password-input` - Password input field

### Buttons
- `login-button` - Main login submit button
- `create-account-button` - Navigate to registration page

### Alerts
- `login-error-alert` - Error message display
- `login-blocked-alert` - Shown instead of `login-error-alert` while the email is blocked after 5 failed attempts ("Too many failed sign-in attempts. Try again in 15 minutes.")

---

## Register Page (`/register`)

`email-input`, `password-input`, `password-confirm-input` and `register-button` are disabled until the
page is ready (connected to the server); text typed earlier would be lost. Tests wait for them to be
enabled (Playwright's `FillAsync` and `ClickAsync` do this) rather than using fixed delays.

### Form Fields
- `email-input` - Email input field
- `password-input` - Password input field
- `password-confirm-input` - Password confirmation field

### Buttons
- `register-button` - Main registration submit button
- `back-to-login-button` - Navigate back to login page

### Messages
- `password-mismatch-message` - Password mismatch warning
- `register-error-alert` - Registration error message
- `register-success-alert` - Registration success message

---

## Home Page (`/`)

### Buttons
- `get-started-signin-button` - Primary call-to-action button (hero section)
- `start-learning-button` - Secondary call-to-action button (bottom section)

---

## Navigation Menu

Order from top to bottom. `---` is a separator (shown only to logged-in users).

- Logged in: Home, Flashcards, Generate, Leaderboard, Connected apps, `---`, How to Start, Examples, About Technicalities, About Me, `---`, Logout
- Visitor: Home, How to Start, Examples, About Technicalities, About Me, Login

### Always Visible Links
- `navbar-brand` - Fiszki logo/brand link
- `nav-home` - Home page link (always the first item)
- `nav-how-to-start` - How to Start page link
- `nav-examples` - Examples page link
- `nav-about-technicalities` - About Technicalities page link
- `nav-about` - About Me page link

### Authenticated User Links
- `nav-flashcards` - Flashcards page link (only visible when logged in, directly below Home)
- `nav-generate` - Generate page link (only visible when logged in)
- `nav-leaderboard` - Leaderboard page link (only visible when logged in)
- `nav-connected-apps` - Connected apps page link (only visible when logged in, below Leaderboard)
- `nav-logout` - Logout button (only visible when logged in, last item of the menu)

### Unauthenticated User Links
- `nav-login` - Login page link (only visible when logged out, last item of the menu)

### Separators
- `nav-separator-account` - Line between the logged-in items and the always visible links (logged in only)
- `nav-separator-logout` - Line between the always visible links and Logout (logged in only)

---

## Flashcards Page (`/flashcards`)

### Page States
- `flashcards-loading-spinner` - Loading spinner
- `flashcards-error-alert` - Error message
- `flashcards-empty-state` - Empty state container (no flashcards)

### Empty State Buttons
- `generate-with-ai-button` - Navigate to Generate page
- `create-manually-button` - Open manual creation modal

### Statistics Cards
- `total-cards-stat` - Total flashcards statistics card
- `total-count` - Total count number
- `ai-cards-stat` - AI-generated flashcards statistics card
- `ai-count` - AI-generated count number
- `manual-cards-stat` - Manual flashcards statistics card
- `manual-count` - Manual count number

### Action Buttons
- `generate-more-cards-button` - Navigate to Generate page
- `add-manual-card-button` - Open manual creation modal
- `toggle-view-mode-button` - Switch between card and list view

### View Containers
- `flashcards-card-view` - Card view container
- `flashcards-list-view` - List view container
- `flashcard-item` - Individual flashcard item

### Manual Card Creation Modal
- `create-manual-card-modal` - Modal container
- `question-front-input` - Question/front content textarea
- `answer-back-input` - Answer/back content textarea
- `tags-input` - Tags input field
- `create-card-button` - Submit/create button
- `cancel-create-button` - Cancel button
- `close-create-modal-button` - Close (X) button
- `create-error-alert` - Error message in modal

### Delete Confirmation Modal
- `delete-confirmation-modal` - Modal container
- `confirm-delete-button` - Confirm delete button
- `cancel-delete-button` - Cancel button (X icon)
- `cancel-delete-modal-button` - Cancel button (text)

### Card Buttons (every card, in card view and list view)
- `archive-card-button` - "I learned it" button (active view only), opens the archive confirmation
- `edit-card-button` - Edit button (active view only; currently does nothing)
- `restore-card-button` - "Restore" button (archived view only), restores at once, no dialog
- `delete-card-button` - Delete button (both views), opens the delete confirmation
  (the buttons also keep their `title` attributes: "I learned it", "Edit", "Restore", "Delete")

### Archive ("I learned it") Confirmation Modal
- `archive-confirmation-modal` - Modal container
- `confirm-archive-button` - Confirm button, archives the flashcard
- `cancel-archive-button` - Cancel button (X icon)
- `cancel-archive-modal-button` - Cancel button (text)

### Learning Progress and Archived View
- `learning-progress` - Learning progress card
- `learning-progress-value` - Percentage text, for example "25%" (archived / all flashcards, rounded down)
- `learning-progress-bar` - Progress bar
- `archived-count` - Number of archived flashcards
- `view-active-button` - Switch to the active (main) list
- `view-archived-button` - Switch to the archived list; its label is "Archived (N)"
- `flashcards-view-empty` - Message shown when the chosen view has no flashcards while the user has some

The `total-count`, `ai-count` and `manual-count` numbers include archived flashcards.

---

## Generate Page (`/generate`)

### Source Input Form
- `source-input-form` - Form container
- `source-text-input` - Source text textarea
- `language-select` - Language selection dropdown
- `max-cards-input` - Maximum cards number input
- `generate-flashcards-button` - Generate button

### Proposals Section
- `proposals-section` - Proposals container
- `proposals-header` - Section header with count
- `accept-all-button` - Accept all proposals button
- `reject-all-button` - Reject all proposals button
- `save-selected-button` - Save selected proposals button

### Individual Proposals
- `proposal-item` - Individual proposal card
- `proposal-front` - Front/question content
- `proposal-back` - Back/answer content
- `proposal-example` - Example text (if available)
- `edit-proposal-button` - Edit proposal button
- `reject-proposal-button` - Reject proposal button
- `undo-reject-button` - Undo rejection button

---

## Leaderboard Page (`/leaderboard`)

Logged-in users only. Open it through the `nav-leaderboard` menu link, not by URL: a full page load drops
the in-memory login.

### Page States
- `leaderboard-page` - Page container
- `leaderboard-loading` - Loading spinner
- `leaderboard-error` - Error alert shown when the leaderboard cannot be loaded

### Motivation Banner
- `leaderboard-banner` - Banner container
- `leaderboard-banner-position` - "You are #N with P points" line
- `leaderboard-banner-leader` - Message shown to the user at position 1 (no rival above)
- `leaderboard-banner-rival` - Nearest user above, with the point gap, or the "same number of points" message
- `leaderboard-banner-same-points` - Number of other users with exactly the same points (only when there are any)
- `leaderboard-banner-own` - The user's own flashcards, archived and learning progress line
- `leaderboard-banner-flashcards` / `leaderboard-banner-archived` / `leaderboard-banner-progress` - Those three numbers
- `leaderboard-generate-button` - Button that opens the Generate page

### Ranking Table
- `leaderboard-table` - Table
- `leaderboard-row` - One row per user (attributes `data-position` and `data-current-user="true|false"`)
- `leaderboard-position` - Position cell
- `leaderboard-user` - Masked email cell (the current user's row ends with "(you)")
- `leaderboard-flashcards` - Number of flashcards the user owns
- `leaderboard-archived` - Number of archived flashcards
- `leaderboard-progress` - Learning progress, for example "25%" (information only, not part of the points)
- `leaderboard-points` - Points cell (flashcards plus 3 per archived flashcard)

### Pagination (30 users per page)
- `leaderboard-pagination` - Pagination container
- `leaderboard-prev` - Previous page button
- `leaderboard-next` - Next page button
- `leaderboard-page-indicator` - "Page N of M" text

---

## Connected Apps Page (`/connected-apps`)

Protected page. Open it through `nav-connected-apps`: a full page load ends the web app login. See `Fiszki.FunctionalTests/Features/ConnectedApps.feature`.

- `connected-apps-page` - Page container
- `connected-apps-loading` - Spinner while the list loads
- `connected-apps-error` - Loading or disconnect error
- `connected-apps-empty` - "No apps are connected to your account."
- `connected-apps-list` - The list; one `connected-app-row` per app, with `data-application-id`
- `connected-app-name`, `connected-app-publisher`, `connected-app-scopes` (items have `data-scope`), `connected-app-date` - Parts of a row
- `connected-app-disconnect` - Opens the confirmation dialog
- `disconnect-confirmation-modal` - Confirmation dialog, with `confirm-disconnect-button` and `cancel-disconnect-button`

## OAuth Sign-in Page (`/oauth/signin`)

Static (not interactive) page that an MCP host sends the user to. See `Fiszki.FunctionalTests/Features/OAuthAuthorization.feature`.

- `oauth-email-input` - Email field
- `oauth-password-input` - Password field
- `oauth-signin-button` - Submit button
- `oauth-signin-error-alert` - "Invalid credentials" (same text for an unknown email, a wrong password and an inactive account)
- `oauth-signin-blocked-alert` - Shown instead of the error alert while the email is blocked after 5 failed attempts
- `oauth-signin-invalid-request` - Shown instead of the form when the return address is not the authorization endpoint

## OAuth Consent Page (`/oauth/consent`)

- `oauth-consent-title` - Heading; contains `oauth-consent-app-name`, the name the app declared
- `oauth-consent-not-verified` - "Not verified by Fiszki" badge
- `oauth-consent-publisher` - Domain that serves the app's metadata document
- `oauth-consent-return-host` - Host the user is sent back to
- `oauth-consent-loopback-warning` - Shown only when every redirect address of the app is a loopback address
- `oauth-consent-scopes` - List of requested access; each item has `data-scope`
- `oauth-consent-data-statement` - Says the data goes to the app and the AI service behind it
- `oauth-consent-form` - Posts the decision to `/connect/authorize`
- `oauth-consent-allow`, `oauth-consent-deny` - Decision buttons
- `oauth-consent-invalid-request` - Shown instead of the page for a bad link or an expired sign-in

## Best Practices for Testers

1. **Always use `data-testid` selectors** instead of CSS classes or text content, as they are more stable.

2. **Wait for elements to be visible** before interacting with them:
   ```csharp
   await Page.GetByTestId("login-button").WaitForAsync(new() { State = WaitForSelectorState.Visible });
   await Page.GetByTestId("login-button").ClickAsync();
   ```

3. **Check button states** before clicking:
   ```csharp
   var isDisabled = await Page.GetByTestId("login-button").IsDisabledAsync();
   ```

4. **Use specific selectors** for better test reliability. For example, use `data-testid="login-button"` instead of searching by button text.

5. **Check for loading states** and wait for them to complete:
   ```csharp
   await Page.GetByTestId("flashcards-loading-spinner").WaitForAsync(new() { State = WaitForSelectorState.Hidden });
   ```

---

## Example Test Scenarios

### Login Flow
```csharp
// Navigate to login
await Page.GetByTestId("nav-login").ClickAsync();

// Fill in credentials
await Page.GetByTestId("email-input").FillAsync("user@example.com");
await Page.GetByTestId("password-input").FillAsync("password123");

// Submit
await Page.GetByTestId("login-button").ClickAsync();

// Verify redirect
await Page.WaitForURLAsync("**/flashcards");
```

### Create Manual Flashcard
```csharp
// Navigate to flashcards
await Page.GetByTestId("nav-flashcards").ClickAsync();

// Open creation modal
await Page.GetByTestId("add-manual-card-button").ClickAsync();

// Fill in flashcard
await Page.GetByTestId("question-front-input").FillAsync("What is 2+2?");
await Page.GetByTestId("answer-back-input").FillAsync("4");
await Page.GetByTestId("tags-input").FillAsync("math, basic");

// Submit
await Page.GetByTestId("create-card-button").ClickAsync();

// Verify creation
await Expect(Page.GetByTestId("create-manual-card-modal")).ToBeHiddenAsync();
```

### Generate Flashcards with AI
```csharp
// Navigate to generate page
await Page.GetByTestId("nav-generate").ClickAsync();

// Enter source text
await Page.GetByTestId("source-text-input").FillAsync("Long educational text here...");

// Set parameters
await Page.GetByTestId("language-select").SelectOptionAsync("en");
await Page.GetByTestId("max-cards-input").FillAsync("10");

// Generate
await Page.GetByTestId("generate-flashcards-button").ClickAsync();

// Wait for proposals
await Page.GetByTestId("proposals-section").WaitForAsync(new() { State = WaitForSelectorState.Visible });

// Accept all and save
await Page.GetByTestId("accept-all-button").ClickAsync();
await Page.GetByTestId("save-selected-button").ClickAsync();
```

---

## Notes

- All selectors are case-sensitive
- Selectors use kebab-case naming convention (e.g., `login-button`, not `loginButton`)
- No application logic was changed - only `data-testid` attributes were added
- These selectors are designed to be stable across UI changes

