---
title: AI generation availability
type: business-rule
summary: Which OpenRouter key a user's AI generation uses (own key, then the application's key, never a silent fallback), the key states and how they are checked, remembered and updated, the texts the Generate and Flashcards pages show when AI generation is not available, the website working without any key, and the fake model of test mode.
tags: [ai, generation, availability, unavailable, openrouter, api-key, key, own-key, personal-key, application-key, key-state, not-configured, rejected, expired, no-credits, unknown, key-check, cache, fake-model, test-mode, manual-creation, logging]
sources:
  - openspec/specs/ai-generation-availability/spec.md
  - Fiszki.FunctionalTests/Features/AiGenerationAvailability.feature
  - Fiszki.Services/Interfaces/IAiGenerationAvailability.cs
  - Fiszki.Services/Models/AiGeneration/AiAvailability.cs
  - Fiszki.Services/Models/AiGeneration/AiGenerationSetupStatus.cs
  - Fiszki.Services/Services/AiGeneration/AiGenerationAvailability.cs
  - Fiszki.Services/Services/AiGeneration/AiKeyStateCache.cs
  - Fiszki.Services/Services/AiGeneration/FakeAiGenerationAvailability.cs
  - Fiszki.Services/Services/AiGeneration/FakeFlashcardProposalGenerator.cs
  - Fiszki.Services/Services/OpenRouter/OpenRouterChatService.cs
  - Fiszki.Services/Services/GenerationService.cs
  - Fiszki.Services/DependencyInjection.cs
  - Components/Shared/AiUnavailableReason.razor
  - Components/Pages/GeneratePage.razor
  - Components/Pages/GeneratePage.razor.cs
  - Components/Pages/Flashcards.razor
  - AiGeneration/AiGenerationStartup.cs
  - Fiszki.Tests/Services/AiGeneration/AiGenerationAvailabilityTests.cs
  - Fiszki.Tests/Services/AiGeneration/AiKeyStateCacheTests.cs
  - Fiszki.Tests/Services/AiGeneration/FakeAiGenerationAvailabilityTests.cs
  - Fiszki.Tests/Integration/AiGeneration/AiAvailabilityIntegrationTests.cs
  - Fiszki.McpServer.Tests/OpenRouterSettingsTests.cs
  - test-mode.sh
  - appsettings.Test.json
  - .github/workflows/ci-cd.yml
  - Fiszki.Services/Models/OpenRouter/OpenRouterOptions.cs
  - Fiszki.Tests/Services/AiGeneration/FlashcardProposalGeneratorTests.cs
verified_commit: 1fa125982ec830e9b3ba99bb9ad0665f4e79101a
confidence: high
---

# AI generation availability

## Rule

Whether a user can generate flashcards with AI depends on **one OpenRouter key per user** and the
**state** of that key. Introduced by change `add-account-panel-and-ai-availability` (archived on
2026-12-22); before it, a missing key ended the user's connection on the Generate page and any AI
failure produced placeholder cards (see [[ai-flashcard-generation]]).

**Which key is used** (`Fiszki.Services/Services/AiGeneration/AiGenerationAvailability.cs` `ResolveKey`):

1. the user's **own key**, saved on the Account page ([[account-settings]]), when it can be decrypted;
2. otherwise the **application's key** (`OpenRouter:ApiKey`);
3. otherwise **no key**.

An own key that OpenRouter rejects, or that has no credits, stays the user's key: the application's key is
**never used in its place**. An own key that can no longer be decrypted counts as no own key, so the
application's key (if any) is used.

**States** (`Fiszki.Services/Models/AiGeneration/AiAvailability.cs` `AiKeyState`):

| State | Meaning | How it is found |
|---|---|---|
| Not configured | no key at all | no OpenRouter call |
| Rejected | OpenRouter does not accept the key (wrong, disabled, revoked, expired) | key check answers 401, or reports an `expires_at` in the past |
| No credits | the key or its account cannot pay | key check answers 402, or reports `limit_remaining` of 0 or less |
| Available | OpenRouter accepted the key | any other accepted key check |
| Unknown | the check could not be completed (timeout, network error, 5xx, unexpected or unreadable answer) | treated as **available** |

AI generation is possible only when the state is available or unknown
(`Fiszki.Services/Models/AiGeneration/AiAvailability.cs` `CanGenerate`).

**Key check.** `GET {BaseUri}key` with the key as bearer token and a 5-second timeout of its own
(`Fiszki.Services/Services/OpenRouter/OpenRouterChatService.cs` `CheckKeyAsync`, `KeyCheckTimeout`); the
mapping to states is `Fiszki.Services/Services/AiGeneration/AiGenerationAvailability.cs` `StateFrom`.

**Remembered state.** One cache for the whole website, keyed by the SHA-256 hash of the key, never the key
itself: 10 minutes for available, rejected and no credits, 1 minute for unknown
(`Fiszki.Services/Services/AiGeneration/AiKeyStateCache.cs` `DefiniteLifetime`, `UnknownLifetime`). So the
application's key is checked once for all users, and a saved, replaced or removed own key takes effect on
the next page view (a different key simply misses the cache).

**Updated by generation results** (`Fiszki.Services/Services/AiGeneration/AiGenerationAvailability.cs`
`Report`): a generation refused with 401 sets the key's state to rejected, with 402 to no credits. A 403 does
**not** change the state, because OpenRouter also answers 403 when it blocks one text (moderation); the state is
forgotten and checked again on the next view.

**What the pages show** when AI generation is not available
(`Components/Shared/AiUnavailableReason.razor` `Parts`; "Account" is a link to `/account`):

| State and key | Reason text |
|---|---|
| Not configured | No OpenRouter API key is set. Add your own key in Account to generate flashcards with AI. |
| Rejected, own key | OpenRouter rejected your API key. It may be wrong, revoked or expired. Update it in Account. |
| Rejected, application's key | OpenRouter rejected the application's API key. You can add your own key in Account. |
| No credits, own key | Your OpenRouter API key has no credits left. Add credits on OpenRouter or change the key in Account. |
| No credits, application's key | The application's OpenRouter API key has no credits left. You can add your own key in Account. |

- **Generate page:** heading "AI generation is not available", the reason, "You can still create flashcards
  manually." and a "Create flashcard manually" button; no source-text form at all
  (`Components/Pages/GeneratePage.razor.cs` `RefreshAvailabilityAsync`, `HandleCreateManually`).
- **Flashcards page:** "Generate More Cards" and "Generate with AI" are disabled, with the same reason next to
  them (`Components/Pages/Flashcards.razor` `LoadAiAvailability`, `AiUnavailable`).
- The Generate menu item stays in every state.

**Generation needs an available key.** The generation service refuses to start for a user whose AI generation
is not available (`Fiszki.Services/Services/GenerationService.cs` `StartAsync`, exception
`AiGenerationUnavailableException`); the page then shows the notice.

**The website works without any key.** The OpenRouter client no longer requires a key when it is created, so
every page, including Generate, opens without one, and the MCP server starts too. When the application has no
key and the fake model is off, the website logs a warning at startup
(`AiGeneration/AiGenerationStartup.cs` `LogAiGenerationSetup`). No page text names a configuration setting.

**Keys are not disclosed.** No key appears on a page, in a log entry, a trace or an error message; the
remembered states are keyed by a hash.

**Fake model in test mode.** In the website's test mode (Test environment, `TestMode` setting or
`--test-mode`), `OpenRouter:UseFakeModel` switches to a fake that never contacts OpenRouter: a key containing
`rejected` is rejected, any other key or no key is available
(`Fiszki.Services/Services/AiGeneration/FakeAiGenerationAvailability.cs` `RejectedMarker`, `StateOf`), and
generation returns the requested number of cards "Test card N" / "Test answer N" / "Test example N", one at
a time with a pause of `OpenRouter:FakeModelCardDelay` before each (150 ms by default, none in
`appsettings.Test.json`), so the Generate page's progress and Cancel can be seen and tested offline
(`Fiszki.Services/Services/AiGeneration/FakeFlashcardProposalGenerator.cs` `StreamAsync`). Outside test mode
the setting is ignored with a startup warning (`Fiszki.Services/DependencyInjection.cs` `AddFiszkiServices`).
Who switches it on: `test-mode.sh` (unless `OPENROUTER_API_KEY` is set), `appsettings.Test.json` (integration
tests); the CI workflow sets `OpenRouter__UseFakeModel=false` so pull requests are tested against the real
model with the pipeline's key.

## Where it applies

- [[ai-flashcard-generation]]: the Generate page shows the notice instead of the form, and a refused or failed
  generation ends in the notice or an error, never in placeholder cards. Since 2026-12-24 the error applies to
  a failure before the first card; a failure after cards arrived keeps them with a warning and Try Again
  (`openspec/specs/ai-generation-availability/spec.md`, requirement "Failed generation shows an error").
- [[flashcard-list-and-filters]]: the two generate buttons of the Flashcards page are disabled with the reason.
- [[manual-flashcard-creation]]: "Create flashcard manually" opens the manual dialog on the Flashcards page.
- [[account-settings]]: the state of the user's own key is shown there, and a new key is checked before it is
  saved.
- [[openrouter-integration]]: the key check and the error mapping that feed the states.
- [[generation-job-flow]]: the key is resolved before the background work starts.
- [[application-logging]]: a saved own key that cannot be read is logged as `OwnKeyUnreadable` with the account
  id, a refusal that changes a key's state as `AiKeyStateReported` (never the key or its hash), and a generation
  refused for an unavailable key as `GenerationRefused` with the state
  (`Fiszki.Services/Services/AiGeneration/AiGenerationAvailability.cs` `ResolveKeyAsync`, `Report`).

## Evidence

- Key resolution and the no-fallback rule (`openspec/specs/ai-generation-availability/spec.md`, requirement
  "Key used for a user"; `Fiszki.Tests/Services/AiGeneration/AiGenerationAvailabilityTests.cs`
  `RejectedOwnKey_IsNotReplacedByTheApplicationKey`, `UnreadableOwnKey_CountsAsNone_AndIsFlagged`).
- States and the check mapping (`openspec/specs/ai-generation-availability/spec.md`, requirements "States of a
  key" and "OpenRouter cannot be reached"; `Fiszki.Tests/Services/AiGeneration/AiGenerationAvailabilityTests.cs`
  `KeyCheck_MapsToState`, `NoKeyAtAll_IsNotConfigured_WithoutAskingOpenRouter`,
  `UnknownState_StillAllowsGeneration`; against stubbed OpenRouter answers,
  `Fiszki.Tests/Integration/AiGeneration/AiAvailabilityIntegrationTests.cs` `KeyStates_FromStubbedOpenRouterAnswers`).
- Cache lifetimes and refusals (`openspec/specs/ai-generation-availability/spec.md`, requirements "Key state is
  remembered for a limited time" and "Generation results update the key state";
  `Fiszki.Tests/Services/AiGeneration/AiKeyStateCacheTests.cs` `TwoPageViewsInARow_AskOpenRouterOnce`,
  `DefiniteState_IsKeptForTenMinutes`, `UnknownState_IsCheckedAgainAfterOneMinute`,
  `RefusedGeneration_OverwritesTheState`, `ForbiddenGeneration_ForgetsTheState_AndChecksAgain`).
- The notice, the reason and the way to manual creation (`Fiszki.FunctionalTests/Features/AiGenerationAvailability.feature`,
  scenario "Without a usable key the Generate page explains why and leads to manual creation";
  `openspec/specs/ai-generation-availability/spec.md`, requirements "Generate page when AI generation is not
  available", "Way to manual creation" and "Flashcards page when AI generation is not available"). The
  scenario uses the seeded user `rejectedkey@example.com`, whose own key is rejected both by the fake model and
  by OpenRouter.
- The website and the MCP server start without any key (`openspec/specs/ai-generation-availability/spec.md`,
  requirement "The website works without a key";
  `Fiszki.Tests/Integration/AiGeneration/AiAvailabilityIntegrationTests.cs`
  `TestMode_WithoutAnyKey_StartsAndCreatesTheGenerationServices`, `Production_WithoutAnyKey_StartsWithoutPersonalKeys`;
  `Fiszki.McpServer.Tests/OpenRouterSettingsTests.cs` `InProduction_WithoutOpenRouterKeys_TheServerStartsAndAnswers`).
- The fake model (`openspec/specs/ai-generation-availability/spec.md`, requirements "Fake AI model in test mode"
  and "CI tests use the real model"; `Fiszki.Tests/Services/AiGeneration/FakeAiGenerationAvailabilityTests.cs`
  `FakeSetting_OutsideTestMode_IsIgnored`, `OwnKeyContainingRejected_IsRejected_AndNotReplacedByTheApplicationKey`;
  `Fiszki.Tests/Integration/AiGeneration/AiAvailabilityIntegrationTests.cs`
  `FakeModelSetting_OutsideTestMode_IsIgnoredWithAWarning`; its cards one at a time, with the pause and
  cancellation, `Fiszki.Tests/Services/AiGeneration/FlashcardProposalGeneratorTests.cs`
  `Fake_ReturnsTheRequestedNumberOfCompleteCards_InOrder`, `Fake_PausesBeforeEachCard`, `Fake_StopsWhenCancelled`).

## Edge cases

- **Unknown is optimistic.** When OpenRouter cannot be reached, the form stays usable; a bad key is then found
  by the generation itself (401 marks it rejected) or by the next check a minute later.
- **One cache per website instance.** States are kept in memory, so several instances each check a key, and a
  restart forgets every state.
- **Without a usable encryption key** every user counts as having no own key, so everybody uses the
  application's key (see [[account-settings]]).
- **The fake model with no key** is available: local browser tests need no key at all.
- **A forbidden (403) generation** shows the general error, not the notice, because the key is not to blame.
- **Key refusals come before any card.** 401, 402, 403 and 429 are HTTP answers to the request, before the
  streamed answer starts, so a generation refused for its key never has cards to keep.

## Related

- [[ai-flashcard-generation]]
- [[account-settings]]
- [[openrouter-integration]]
- [[generation-job-flow]]
- [[flashcard-list-and-filters]]
- [[manual-flashcard-creation]]
- [[ci-cd-and-startup]]
- [[glossary]]
