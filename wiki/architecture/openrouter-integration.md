---
title: OpenRouter integration
type: architecture
summary: The minimal OpenRouter chat client Fiszki uses for AI generation and key checks: the API key sent with each request (the user's own or the application's), the streamed completion generation uses (server-sent events, errors inside the stream, an idle timeout, closing the answer on cancel), the key check against OpenRouter's key endpoint, which options are actually used, how HTTP errors (401, 402, 403, 429, 5xx) are mapped, the fake model of test mode, where the keys come from, and that there are no retries or rate limiting.
tags: [openrouter, ai, llm, client, http, configuration, api-key, own-key, application-key, key-check, structured-output, json-schema, streaming, sse, server-sent-events, stream-error, idle-timeout, cancel, max-tokens, errors, typed-exceptions, unauthorized, insufficient-credits, forbidden, retry, rate-limit, token-usage, gpt-4o-mini, fake-model, logging]
sources:
  - Fiszki.Services/Interfaces/OpenRouter/IOpenRouterChatService.cs
  - Fiszki.Services/Services/OpenRouter/OpenRouterChatService.cs
  - Fiszki.Services/Services/OpenRouter/RateLimiters.cs
  - Fiszki.Services/Models/OpenRouter/OpenRouterOptions.cs
  - Fiszki.Services/Models/OpenRouter/ChatModels.cs
  - Fiszki.Services/Exceptions/OpenRouter/OpenRouterExceptions.cs
  - Fiszki.Services/Services/GenerationService.cs
  - Fiszki.Services/DependencyInjection.cs
  - appsettings.json
  - appsettings.Test.json
  - .github/workflows/ci-cd.yml
  - README.md
  - Components/Pages/AboutTechnicalities.razor
  - Fiszki.Services/Services/AiGeneration/OpenRouterFlashcardProposalGenerator.cs
  - Fiszki.Services/Services/AiGeneration/AiGenerationAvailability.cs
  - Fiszki.Services/Services/AiGeneration/FlashcardStreamParser.cs
  - Fiszki.Services/Services/AiGeneration/FakeFlashcardProposalGenerator.cs
  - Fiszki.Tests/Services/OpenRouter/OpenRouterChatServiceTests.cs
  - Fiszki.Tests/Services/OpenRouter/OpenRouterChatServiceStreamTests.cs
  - Fiszki.Tests/Integration/AiGeneration/AiAvailabilityIntegrationTests.cs
  - test-mode.sh
  - openspec/changes/archive/2026-12-24-refresh-generate-page-with-live-progress/tasks.md
verified_commit: 1fa125982ec830e9b3ba99bb9ad0665f4e79101a
confidence: high
---

# OpenRouter integration

## Responsibility

A small client that sends chat requests to the OpenRouter API and returns the text or a parsed
JSON object, and asks OpenRouter about an API key. It has two callers: the OpenRouter proposal
generator of [[ai-flashcard-generation]] and the key states of [[ai-generation-availability]]. The
code calls itself an "MVP version": it supports non-streaming completion, structured (JSON schema)
completion, streamed completion and the key check, nothing else. Generation uses the streamed
completion since change `refresh-generate-page-with-live-progress` (archived on 2026-12-24).

## Structure

- **Contract:** `Fiszki.Services/Interfaces/OpenRouter/IOpenRouterChatService.cs`
  `IOpenRouterChatService` has `CreateSession` (model and API key), `SetSystemMessage`,
  `AddUserMessage`, `AddAssistantMessage`, `CreateOptions`, `CompleteAsync`,
  `CompleteStructuredAsync`, `StreamAsync` and `CheckKeyAsync`.
- **Client:** `Fiszki.Services/Services/OpenRouter/OpenRouterChatService.cs`
  `OpenRouterChatService` implements it with an `HttpClient`.
- **Models:** `Fiszki.Services/Models/OpenRouter/ChatModels.cs` (session, messages, options,
  results) and `Fiszki.Services/Models/OpenRouter/OpenRouterOptions.cs` `OpenRouterOptions`.
- **Errors:** `Fiszki.Services/Exceptions/OpenRouter/OpenRouterExceptions.cs`.

## How a request works

1. The caller creates a session for a model **and an API key** (the key resolved for the user,
   see [[ai-generation-availability]]), sets a system message, adds a user message and builds
   options (temperature, maximum tokens, optional JSON schema).
2. `CompleteStructuredAsync` attaches the schema and calls `CompleteAsync`.
3. The client sends one `POST chat/completions` to the base address with the session's key as
   bearer token, set on that request only (not on the shared client), an
   application-identifying `User-Agent`, the optional `HTTP-Referer` and `X-Title` headers from
   configuration, and a correlation id. The request asks for a strict JSON-schema response when a
   schema is given. The timeout comes from configuration.
4. The first choice of the response is returned with token usage, finish reason and duration.
   For structured calls the text is parsed into the requested type.

This is the non-streamed path (`CompleteAsync`, `CompleteStructuredAsync`); generation no longer uses
it, but it stays covered by its tests.

What generation sends: model `openai/gpt-4o-mini`, temperature 0.7, a strict schema named
`flashcard_generation_response`, a streamed answer, and at most 200 plus 120 tokens per requested card
(`Fiszki.Services/Services/AiGeneration/OpenRouterFlashcardProposalGenerator.cs` `StreamAsync`, `MaxTokensFor`).
The generator feeds each part of the answer to
`Fiszki.Services/Services/AiGeneration/FlashcardStreamParser.cs` `Append`, which cuts complete flashcards out of
the partial JSON, and returns each card at once; an answer that ends with finish reason `length` throws
`AiAnswerCutShortException` after the cards it completed, an answer whose JSON is incomplete or lacks a field is
unreadable (`OpenRouterSchemaValidationException`, logged as `StreamedAnswerUnreadable` with the reading position
only). Measured on 2026-12-24, an answer takes about 45 tokens per card, so the limit leaves a margin of about
2.6 (`openspec/changes/archive/2026-12-24-refresh-generate-page-with-live-progress/tasks.md`, task 2.4).

## Streamed completion

`Fiszki.Services/Services/OpenRouter/OpenRouterChatService.cs` `StreamAsync` returns the parts of the answer
(`Fiszki.Services/Models/OpenRouter/ChatModels.cs` `ChatStreamChunk`: the text it adds, the finish reason, the
usage) as they arrive:

1. It sends the same request with `stream: true` and reads only the response headers before returning
   (`StartStreamAsync`). A refusal before the answer starts (401, 402, 403, 429, 5xx) goes through
   `HandleErrorResponseAsync` and keeps its typed exception.
2. It reads the body line by line (`ReadStreamLineAsync`): blank lines and comment lines such as
   `: OPENROUTER PROCESSING` are skipped, `data: [DONE]` ends the answer, every other `data:` line is one part,
   read with `ReadStreamChunk`.
3. A part with a top-level `error`, or with finish reason `error`, throws `OpenRouterStreamException` carrying
   only OpenRouter's error code; it is logged as `OpenRouterStreamErrorReported` (Warning). OpenRouter reports
   errors this way once the answer has started, because the status 200 is already sent.
4. **Idle timeout.** While reading, a timer of `StreamIdleTimeout` (default 30 seconds) restarts after each
   `data:` line; keep-alive comments do not restart it, so an answer that only sends comments still times out.
   A stalled answer, a connection that breaks or a body that ends before `[DONE]` throws
   `OpenRouterTransientException` and is logged as `OpenRouterCallFailed`. `RequestTimeout` (the `HttpClient`
   timeout) bounds only the time until the answer starts, not the reading of an answer that keeps arriving
   (`Fiszki.Tests/Services/OpenRouter/OpenRouterChatServiceStreamTests.cs` `Stream_ThatHasStarted_IsNotCutByTheRequestTimeout`).
5. When the answer ends it logs `OpenRouterCompletionCompleted` with the token usage of the last part.
   Cancelling (or the reader stopping) disposes the response, which closes the connection; OpenRouter then
   stops the model and its billing for providers that support it, OpenAI among them. A cancellation is logged
   at Debug (`OpenRouterCallCancelled`).

No part's text is ever logged; a part that cannot be read is logged by its length and reading position only.

## Key check

`Fiszki.Services/Services/OpenRouter/OpenRouterChatService.cs` `CheckKeyAsync` sends `GET key` (OpenRouter's
key-information endpoint) with the key as bearer token and a 5-second timeout of its own (`KeyCheckTimeout`),
and never throws for an OpenRouter or network problem. The result
(`Fiszki.Services/Models/OpenRouter/ChatModels.cs` `KeyCheckResult`):

| Answer | Outcome |
|---|---|
| 200 with a `data` object | accepted, with `limit_remaining` and `expires_at` when present (`ReadKeyDetails`) |
| 401 | unauthorized |
| 402 | payment required |
| anything else, an unreadable body, a timeout, a network error | unknown |

How the outcomes become key states, and how long they are remembered, is in [[ai-generation-availability]].
The key is never written to the log; only the status code or the outcome is.

## Errors

Any HTTP error is turned into a typed exception
(`Fiszki.Services/Services/OpenRouter/OpenRouterChatService.cs` `HandleErrorResponseAsync`):

| HTTP status | Exception |
|---|---|
| 401 | `OpenRouterAuthException` |
| 402 | `OpenRouterInsufficientCreditsException` |
| 403 | `OpenRouterForbiddenException` (a guardrail or budget block, or moderation of one text; not an authentication failure) |
| 404 | `OpenRouterModelNotFoundException` |
| 429 | `OpenRouterRateLimitException` (carries `RetryAfter` when the header is present) |
| 400 | `OpenRouterFatalException` |
| 500, 502, 503, 504 | `OpenRouterTransientException` |
| anything else | `OpenRouterFatalException` |

Other failures (network, timeout, a stalled or broken stream) are wrapped in `OpenRouterTransientException`.
An empty or unparsable response, or an unreadable part of a stream, is `OpenRouterFatalException`; a
structured response that does not fit the requested type is `OpenRouterSchemaValidationException`; an error
inside a stream is `OpenRouterStreamException` (error code only). Neither the error body nor the answer is
written to the log or into an exception message, because an error body can quote the prompt (a moderation
refusal) and a `JsonException` message quotes the text it could not read: a refused call is logged as
`OpenRouterCallRefused` with the status, OpenRouter's error code (`error.code`) and the correlation id, an
unreadable answer by its length and the JSON path and position where reading stopped, and the exception
messages keep only the status and the error code (`Fiszki.Services/Services/OpenRouter/OpenRouterChatService.cs`
`HandleErrorResponseAsync`, `ReadErrorCode`; change `add-log-export`, see [[application-logging]]). A call the
caller cancels is not an error: the cancellation is passed on as it is and logged at Debug. Each completed
call is logged as `OpenRouterCompletionCompleted` with the model, the duration and the token counts. The
generation flow tells them apart: 401 and 402 end the job with a key failure kind and
update the key's state, 429 gets its own message, everything else (403 included) the general error; no
placeholder cards are made, and the cards that arrived before a failure inside the stream are kept, see
[[generation-job-flow]]. Until change `add-account-panel-and-ai-availability`
(archived on 2026-12-22) 401 and 403 were both `OpenRouterAuthException`, 402 was a fatal error, and every
failure was replaced by placeholder cards.

## What is not implemented

- **No retries.** The "transient" and "fatal" exception types exist, but nothing retries. The About
  Technicalities page claims only what the code does: HTTP errors become typed exceptions and a failed
  AI call shows an error the user can retry (its earlier "retry logic" claim was removed by change
  `update-about-technicalities-page`, its "placeholder cards" claim by change
  `add-account-panel-and-ai-availability`, see [[information-pages]]).
- **No rate limiting in use.** `Fiszki.Services/Services/OpenRouter/RateLimiters.cs`
  `SemaphoreRateLimiter` exists but is never registered or called.
- **No model registry, no cost calculation:** the result's cost is always 0 (a TODO in the code).
- **Some options are never read.** `MaxConcurrentRequests`, `EnableStructuredValidation` and
  `ModelCacheTtl` are defined and set in the settings files, but no code uses them (the limiter that
  would read `MaxConcurrentRequests` is itself unused). The unused `EnableStreaming` was removed on
  2026-12-24, when streaming was implemented.
- **No test against the real OpenRouter.** The client is tested against stubbed HTTP answers
  (`Fiszki.Tests/Services/OpenRouter/OpenRouterChatServiceTests.cs` `EachRequest_CarriesTheKeyOfItsOwnSession`,
  `ErrorAnswers_BecomeTheirOwnExceptions`, `CheckKey_RefusalsAndOtherAnswers`, `CheckKey_NoAnswerInTime_IsUnknown`,
  `NoLogEntry_ContainsTheKey`), the streamed completion against stubbed bodies in OpenRouter's format
  (`Fiszki.Tests/Services/OpenRouter/OpenRouterChatServiceStreamTests.cs`: parts, comments and `[DONE]`, usage,
  an error inside the answer, refusals before it, cancellation closing the response, a stalled stream, keep-alive
  comments only, an unreadable part, no answer text in the log), and the key states against a stubbed handler in the whole website
  (`Fiszki.Tests/Integration/AiGeneration/AiAvailabilityIntegrationTests.cs` `KeyStates_FromStubbedOpenRouterAnswers`).
  Only the CI browser tests reach the real OpenRouter.

## Configuration

Section `OpenRouter`, bound to `Fiszki.Services/Models/OpenRouter/OpenRouterOptions.cs`
`OpenRouterOptions`:

| Key | Used | Meaning |
|---|---|---|
| `ApiKey` | yes | The **application's** key, used for every user who has not saved their own. Optional: without it (and without an own key) AI generation is not available, but every page works and the client is still created |
| `UserKeyEncryptionKey` | yes | 32 bytes in base64 that encrypt the keys users save, see [[account-settings]]; optional in Development and test mode (a temporary key is used) |
| `UseFakeModel` | yes | In test mode only: generation and key states use the fake model, see [[ai-generation-availability]] |
| `BaseUri` | yes | API base address, default `https://openrouter.ai/api/v1/` |
| `Referer` | yes | Optional `HTTP-Referer` header |
| `Title` | yes | Optional `X-Title` header |
| `RequestTimeout` | yes | Must be positive; default 60 seconds; bounds the time until an answer starts |
| `StreamIdleTimeout` | yes | Must be positive; default 30 seconds; how long a streamed answer may go without a new part |
| `FakeModelCardDelay` | yes | In test mode only: the fake model's pause before each card, default 150 ms, `00:00:00` in `appsettings.Test.json` (`Fiszki.Services/Services/AiGeneration/FakeFlashcardProposalGenerator.cs` `StreamAsync`) |
| `MaxConcurrentRequests`, `EnableStructuredValidation`, `ModelCacheTtl` | no | See "What is not implemented" |

The key is never stored in the repository's main settings: `appsettings.json` has it empty, and
`README.md` tells developers to set it with user secrets or the environment variable
`OpenRouter__ApiKey`. A user's own key is stored encrypted in the database instead, see
[[account-settings]]. The test settings file (`appsettings.Test.json`, loaded by the integration tests)
contains a short value (8 characters) that is not shaped like an OpenRouter key, and switches the fake
model on. CI starts the application in test mode with the key taken from a repository secret and
`OpenRouter__UseFakeModel=false` (`.github/workflows/ci-cd.yml` job `functional-tests`), so the functional
tests there run against the real model. That job runs for pull requests only, so only pull requests call
the real model from CI, see [[ci-cd-and-startup]]. A local test-mode run (`test-mode.sh`) uses the fake
model, or the real one when `OPENROUTER_API_KEY` is set. The name of the base-address key is `BaseUri`;
`README.md` calls it `BaseUrl`, which the code does not read.

## Wiring

`Fiszki.Services/DependencyInjection.cs` `AddFiszkiServices` binds the options, registers a typed
HTTP client for the class and registers `IOpenRouterChatService` as scoped. See
[[application-layers]].

## Behavior worth knowing (code reading, no tests)

- **The client is created without any key.** The constructor checks only the timeout; the key comes
  with each session. Until 2026-12-22 the constructor threw when `ApiKey` was empty, so without a key the
  Generate page could not be created and the user's connection ended. Covered now by
  `Fiszki.Tests/Services/OpenRouter/OpenRouterChatServiceTests.cs` `Constructor_WithoutAnyConfiguredKey_DoesNotThrow`
  and `Fiszki.Tests/Integration/AiGeneration/AiAvailabilityIntegrationTests.cs`
  `TestMode_WithoutAnyKey_StartsAndCreatesTheGenerationServices`.
- **The typed client's configuration is not used (code reading).** `IOpenRouterChatService` is registered
  as `OpenRouterChatService` directly, so the container builds it with the default `HttpClient`, not the
  typed client configured by `AddHttpClient<OpenRouterChatService>`. It works because the constructor sets
  the base address (when missing) and the timeout itself.
- **Large requests are no longer cut off by a fixed limit.** Until 2026-12-24 the response was limited to
  2000 tokens while a full 50-card answer needs about 2250; the limit now grows with the cards requested, and
  an answer that still reaches it keeps the cards it completed (finish reason `length`, see
  [[generation-job-flow]]). In two measured 50-card requests the model itself stopped after 36 and 37 cards.

## Discrepancies

The historical plan for this client (openrouter-service-implementation-plan.md in the old `.ai`
folder) describes a much larger design: streaming, retries with a circuit breaker, a token-bucket
rate limiter, a model registry and cost calculation. The code implements only the minimal
non-streaming, structured and (since 2026-12-24) streamed completion described above, without retries,
rate limiting, a model registry or cost calculation. The code wins.

## Related

- [[ai-flashcard-generation]]
- [[ai-generation-availability]]
- [[account-settings]]
- [[generation-job-flow]]
- [[application-layers]]
- [[information-pages]]
- [[ci-cd-and-startup]]
