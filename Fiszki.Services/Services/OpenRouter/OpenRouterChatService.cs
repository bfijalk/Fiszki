using System.Diagnostics;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Fiszki.Services.Interfaces.OpenRouter;
using Fiszki.Services.Models.OpenRouter;
using Fiszki.Services.Models.OpenRouter.Dtos;
using Fiszki.Services.Exceptions.OpenRouter;

namespace Fiszki.Services.Services.OpenRouter;

/// <summary>
/// OpenRouter chat completion service implementation (MVP version)
/// </summary>
public partial class OpenRouterChatService : IOpenRouterChatService
{
    private readonly HttpClient _httpClient;
    private readonly OpenRouterOptions _options;
    private readonly ILogger<OpenRouterChatService> _logger;
    private readonly JsonSerializerOptions _jsonOptions;

    public OpenRouterChatService(
        HttpClient httpClient,
        IOptions<OpenRouterOptions> options,
        ILogger<OpenRouterChatService> logger)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _options = options.Value ?? throw new ArgumentNullException(nameof(options));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        // Configure HTTP client
        ConfigureHttpClient();

        // Configure JSON serialization options
        _jsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = false,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
        };

        // Validate critical options
        ValidateOptions();
    }

    public async Task<ChatCompletionResult> CompleteAsync(
        ChatSession session, 
        ChatCompletionOptions? options = null, 
        CancellationToken cancellationToken = default)
    {
        ValidateSession(session);
        options ??= new ChatCompletionOptions();

        var requestPayload = BuildRequestPayload(session, options);
        var startTime = DateTime.UtcNow;

        try
        {
            Log.OpenRouterCompletionStarted(_logger, session.Model);

            var response = await SendRequestAsync(requestPayload, session.ApiKey, cancellationToken);
            var responseDto = await DeserializeResponseAsync<ChatCompletionResponseDto>(response, cancellationToken);

            var duration = DateTime.UtcNow - startTime;
            var result = MapToCompletionResult(responseDto, duration);

            Log.OpenRouterCompletionCompleted(_logger, session.Model, (long)duration.TotalMilliseconds,
                result.Usage.PromptTokens, result.Usage.CompletionTokens, result.Usage.TotalTokens, result.FinishReason);

            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The caller gave up (the user left the page or cancelled): not an error, and not a failure of OpenRouter
            // either, so the cancellation goes on as it is (change add-log-export, design D7).
            Log.OpenRouterCallCancelled(_logger, (long)(DateTime.UtcNow - startTime).TotalMilliseconds);
            throw;
        }
        catch (Exception ex) when (!(ex is OpenRouterException))
        {
            var duration = DateTime.UtcNow - startTime;
            Log.OpenRouterCallFailed(_logger, ex, (long)duration.TotalMilliseconds);
            throw new OpenRouterTransientException("Failed to complete chat request", ex, duration: duration);
        }
    }

    public async Task<StructuredResult<T>> CompleteStructuredAsync<T>(
        ChatSession session, 
        JsonSchemaDescriptor schema, 
        ChatCompletionOptions? options = null, 
        CancellationToken cancellationToken = default)
    {
        ValidateSession(session);
        options ??= new ChatCompletionOptions();
        options.StructuredSchema = schema;

        var baseResult = await CompleteAsync(session, options, cancellationToken);

        try
        {
            var deserializedData = JsonSerializer.Deserialize<T>(baseResult.Content, _jsonOptions);
            if (deserializedData == null)
            {
                throw new OpenRouterSchemaValidationException(
                    "Failed to deserialize structured response", 
                    new[] { "Deserialized data is null" },
                    baseResult.RequestId);
            }

            return new StructuredResult<T>
            {
                Data = deserializedData,
                RawJson = baseResult.Content,
                BaseResult = baseResult
            };
        }
        catch (JsonException ex)
        {
            // A JsonException's message quotes the input, here the generated flashcards: only where reading stopped
            // goes on, never the message or the exception itself (change add-log-export, design D7).
            Log.OpenRouterAnswerDoesNotMatchSchema(_logger, schema.Name, ex.Path, ex.LineNumber, ex.BytePositionInLine);
            throw new OpenRouterSchemaValidationException(
                $"Failed to deserialize response according to schema '{schema.Name}'", 
                new[] { $"The answer does not match the schema at {ex.Path ?? "$"}" },
                baseResult.RequestId);
        }
    }

    public async IAsyncEnumerable<ChatStreamChunk> StreamAsync(
        ChatSession session,
        ChatCompletionOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ValidateSession(session);
        options ??= new ChatCompletionOptions();
        options.Stream = true;

        var requestPayload = BuildRequestPayload(session, options);
        var elapsed = Stopwatch.StartNew();
        Log.OpenRouterCompletionStarted(_logger, session.Model);

        // Disposing the response closes the connection, which stops the model (OpenRouter's stream cancellation):
        // whether the caller cancels, stops reading or the answer fails (change
        // refresh-generate-page-with-live-progress, design D1).
        var started = await StartStreamAsync(requestPayload, session.ApiKey, elapsed, cancellationToken);
        using var response = started.Response;
        await using var body = started.Body;
        using var reader = new StreamReader(body, Encoding.UTF8);
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        idle.CancelAfter(_options.StreamIdleTimeout);

        TokenUsage? usage = null;
        string? finishReason = null;
        while (true)
        {
            var line = await ReadStreamLineAsync(reader, idle, elapsed, cancellationToken);

            // Blank lines separate events; lines starting with ':' are keep-alive comments such as
            // ": OPENROUTER PROCESSING", and other fields (event:, id:) are not used. None of them proves that the
            // answer moves on, so none restarts the idle timeout.
            if (!line.StartsWith("data:", StringComparison.Ordinal))
            {
                continue;
            }

            idle.CancelAfter(_options.StreamIdleTimeout);
            var data = line["data:".Length..].Trim();
            if (data == "[DONE]")
            {
                break;
            }

            var chunk = ReadStreamChunk(data, elapsed);
            usage = chunk.Usage ?? usage;
            finishReason = chunk.FinishReason ?? finishReason;
            yield return chunk;
        }

        usage ??= new TokenUsage();
        Log.OpenRouterCompletionCompleted(_logger, session.Model, elapsed.ElapsedMilliseconds,
            usage.PromptTokens, usage.CompletionTokens, usage.TotalTokens, finishReason);
    }

    /// <summary>
    /// Sends the streamed request and opens its body. A refusal before the answer starts keeps the exceptions of
    /// <see cref="HandleErrorResponseAsync"/>; anything else that goes wrong is transient.
    /// </summary>
    private async Task<(HttpResponseMessage Response, Stream Body)> StartStreamAsync(
        ChatCompletionRequestDto payload, string apiKey, Stopwatch elapsed, CancellationToken cancellationToken)
    {
        HttpResponseMessage? response = null;
        try
        {
            response = await SendRequestAsync(payload, apiKey, cancellationToken, HttpCompletionOption.ResponseHeadersRead);
            return (response, await response.Content.ReadAsStreamAsync(cancellationToken));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            response?.Dispose();
            Log.OpenRouterCallCancelled(_logger, elapsed.ElapsedMilliseconds);
            throw;
        }
        catch (Exception ex) when (ex is not OpenRouterException)
        {
            response?.Dispose();
            Log.OpenRouterCallFailed(_logger, ex, elapsed.ElapsedMilliseconds);
            throw new OpenRouterTransientException("Failed to start the streamed answer", ex, duration: elapsed.Elapsed);
        }
    }

    /// <summary>
    /// The next line of the streamed answer. Turns the caller's cancellation into a logged cancellation, the idle
    /// timeout into a stalled answer, and a connection that breaks or ends before <c>[DONE]</c> into a broken one.
    /// </summary>
    private async Task<string> ReadStreamLineAsync(
        StreamReader reader, CancellationTokenSource idle, Stopwatch elapsed, CancellationToken cancellationToken)
    {
        string? line;
        try
        {
            line = await reader.ReadLineAsync(idle.Token);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Log.OpenRouterCallCancelled(_logger, elapsed.ElapsedMilliseconds);
            throw;
        }
        catch (Exception ex) when (idle.IsCancellationRequested)
        {
            Log.OpenRouterCallFailed(_logger, ex, elapsed.ElapsedMilliseconds);
            throw new OpenRouterTransientException(
                $"The streamed answer stalled: no part arrived for {_options.StreamIdleTimeout.TotalSeconds:0.#} seconds",
                ex, duration: elapsed.Elapsed);
        }
        catch (Exception ex)
        {
            Log.OpenRouterCallFailed(_logger, ex, elapsed.ElapsedMilliseconds);
            throw new OpenRouterTransientException("The streamed answer broke off", ex, duration: elapsed.Elapsed);
        }

        if (line is null)
        {
            var ended = new OpenRouterTransientException("The streamed answer ended before it was complete",
                duration: elapsed.Elapsed);
            Log.OpenRouterCallFailed(_logger, ended, elapsed.ElapsedMilliseconds);
            throw ended;
        }

        return line;
    }

    /// <summary>
    /// Reads one part of a streamed answer: its text, its finish reason and the usage. An error inside the answer
    /// throws with OpenRouter's error code only. Neither the log nor an exception carries the part's text: it is the
    /// AI model's answer (spec observability, "Streamed flashcards are not logged above Debug").
    /// </summary>
    private ChatStreamChunk ReadStreamChunk(string json, Stopwatch elapsed)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new JsonException("A part of the streamed answer is not a JSON object");
            }

            var text = string.Empty;
            string? finishReason = null;
            if (root.TryGetProperty("choices", out var choices) && choices.ValueKind == JsonValueKind.Array
                                                                 && choices.GetArrayLength() > 0)
            {
                var choice = choices[0];
                if (choice.TryGetProperty("delta", out var delta) && delta.ValueKind == JsonValueKind.Object
                    && delta.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String)
                {
                    text = content.GetString() ?? string.Empty;
                }

                if (choice.TryGetProperty("finish_reason", out var reason) && reason.ValueKind == JsonValueKind.String)
                {
                    finishReason = reason.GetString();
                }
            }

            // OpenRouter ends a stream that failed after it started with a top-level error and finish reason "error".
            var hasError = root.TryGetProperty("error", out var error) && error.ValueKind != JsonValueKind.Null;
            if (hasError || finishReason == "error")
            {
                var errorCode = error.ValueKind == JsonValueKind.Object ? ReadErrorCode(error) : null;
                Log.OpenRouterStreamErrorReported(_logger, errorCode, elapsed.ElapsedMilliseconds);
                throw new OpenRouterStreamException(errorCode);
            }

            var usage = root.TryGetProperty("usage", out var usageElement) && usageElement.ValueKind == JsonValueKind.Object
                ? new TokenUsage
                {
                    PromptTokens = ReadInt(usageElement, "prompt_tokens"),
                    CompletionTokens = ReadInt(usageElement, "completion_tokens"),
                    TotalTokens = ReadInt(usageElement, "total_tokens")
                }
                : null;

            return new ChatStreamChunk { TextDelta = text, FinishReason = finishReason, Usage = usage };
        }
        catch (JsonException ex)
        {
            // A JsonException's message can quote the input: only its length and where reading stopped go on.
            Log.OpenRouterResponseUnreadable(_logger, nameof(ChatStreamChunk), json.Length, ex.Path, ex.LineNumber,
                ex.BytePositionInLine);
            throw new OpenRouterFatalException(
                $"Failed to parse a part of OpenRouter's streamed answer at {ex.Path ?? "$"} (line {ex.LineNumber}, byte {ex.BytePositionInLine})");
        }

        static int ReadInt(JsonElement element, string name) =>
            element.TryGetProperty(name, out var value) && value.TryGetInt32(out var number) ? number : 0;
    }

    /// <summary>How long a key check may take before its outcome is unknown (design D1).</summary>
    internal TimeSpan KeyCheckTimeout { get; init; } = TimeSpan.FromSeconds(5);

    public async Task<KeyCheckResult> CheckKeyAsync(string apiKey, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new ArgumentException("An API key is required", nameof(apiKey));

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(KeyCheckTimeout);

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "key");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

            using var response = await _httpClient.SendAsync(request, timeout.Token);
            switch (response.StatusCode)
            {
                case System.Net.HttpStatusCode.OK:
                    return ReadKeyDetails(await response.Content.ReadAsStringAsync(timeout.Token));
                case System.Net.HttpStatusCode.Unauthorized:
                    // The caller turns the answer into the key's state and logs what follows from it (design D7).
                    Log.OpenRouterKeyCheckAnswered(_logger, (int)response.StatusCode);
                    return new KeyCheckResult(KeyCheckOutcome.Unauthorized);
                case System.Net.HttpStatusCode.PaymentRequired:
                    Log.OpenRouterKeyCheckAnswered(_logger, (int)response.StatusCode);
                    return new KeyCheckResult(KeyCheckOutcome.PaymentRequired);
                default:
                    Log.OpenRouterKeyCheckFailed(_logger, KeyCheckFailure.UnexpectedStatus, (int)response.StatusCode);
                    return KeyCheckResult.Unknown;
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            Log.OpenRouterKeyCheckFailed(_logger, KeyCheckFailure.Timeout, null);
            return KeyCheckResult.Unknown;
        }
        catch (HttpRequestException ex)
        {
            Log.OpenRouterKeyCheckFailed(_logger, KeyCheckFailure.Unreachable, (int?)ex.StatusCode);
            return KeyCheckResult.Unknown;
        }
    }

    /// <summary>Reads <c>data.limit_remaining</c> and <c>data.expires_at</c>; an unreadable body is unknown.</summary>
    private KeyCheckResult ReadKeyDetails(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (!document.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
            {
                Log.OpenRouterKeyCheckFailed(_logger, KeyCheckFailure.NoKeyDetails, 200);
                return KeyCheckResult.Unknown;
            }

            decimal? limitRemaining = data.TryGetProperty("limit_remaining", out var limit) && limit.ValueKind == JsonValueKind.Number
                ? limit.GetDecimal()
                : null;
            DateTimeOffset? expiresAt = data.TryGetProperty("expires_at", out var expires)
                                        && expires.ValueKind == JsonValueKind.String
                                        && DateTimeOffset.TryParse(expires.GetString(), System.Globalization.CultureInfo.InvariantCulture,
                                            System.Globalization.DateTimeStyles.AssumeUniversal, out var parsed)
                ? parsed
                : null;

            return new KeyCheckResult(KeyCheckOutcome.Accepted, limitRemaining, expiresAt);
        }
        catch (JsonException)
        {
            Log.OpenRouterKeyCheckFailed(_logger, KeyCheckFailure.UnreadableBody, 200);
            return KeyCheckResult.Unknown;
        }
    }

    public ChatSession CreateSession(string model, string apiKey)
    {
        if (string.IsNullOrWhiteSpace(model))
            throw new ArgumentException("Model cannot be null or empty", nameof(model));
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new ArgumentException("An API key is required", nameof(apiKey));

        return new ChatSession
        {
            Model = model,
            ApiKey = apiKey,
            SessionId = Guid.NewGuid().ToString()
        };
    }

    public void SetSystemMessage(ChatSession session, string content)
    {
        if (session == null) throw new ArgumentNullException(nameof(session));
        if (string.IsNullOrWhiteSpace(content)) throw new ArgumentException("Content cannot be null or empty", nameof(content));

        session.SetSystemMessage(content);
        Log.SystemMessageSet(_logger, session.SessionId);
    }

    public void AddUserMessage(ChatSession session, string content, MessageMetadata? metadata = null)
    {
        if (session == null) throw new ArgumentNullException(nameof(session));
        if (string.IsNullOrWhiteSpace(content)) throw new ArgumentException("Content cannot be null or empty", nameof(content));

        session.AddMessage(new ChatMessage
        {
            Role = "user",
            Content = content,
            Metadata = metadata ?? new MessageMetadata()
        });

        Log.UserMessageAdded(_logger, session.SessionId);
    }

    public void AddAssistantMessage(ChatSession session, string content, MessageMetadata? metadata = null)
    {
        if (session == null) throw new ArgumentNullException(nameof(session));
        if (string.IsNullOrWhiteSpace(content)) throw new ArgumentException("Content cannot be null or empty", nameof(content));

        session.AddMessage(new ChatMessage
        {
            Role = "assistant",
            Content = content,
            Metadata = metadata ?? new MessageMetadata()
        });

        Log.AssistantMessageAdded(_logger, session.SessionId);
    }

    public ChatCompletionOptions CreateOptions(Action<ChatCompletionOptionsBuilder> build)
    {
        if (build == null) throw new ArgumentNullException(nameof(build));

        var builder = new ChatCompletionOptionsBuilder();
        build(builder);
        return builder.Build();
    }

    private void ConfigureHttpClient()
    {
        if (_httpClient.BaseAddress == null)
        {
            _httpClient.BaseAddress = _options.BaseUri;
        }

        // The API key is not set here: each request carries the key of its session (design D1).
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("FiszkiOpenRouterClient/1.0");

        if (!string.IsNullOrWhiteSpace(_options.Referer))
        {
            _httpClient.DefaultRequestHeaders.Add("HTTP-Referer", new[] { _options.Referer });
        }

        if (!string.IsNullOrWhiteSpace(_options.Title))
        {
            _httpClient.DefaultRequestHeaders.Add("X-Title", new[] { _options.Title });
        }

        _httpClient.Timeout = _options.RequestTimeout;
    }

    private void ValidateOptions()
    {
        // No API key check here: the client must be creatable without any key, or the Generate page cannot
        // be created and the user's connection ends (spec ai-generation-availability, "The website works
        // without a key"). The key comes with each session.
        if (_options.RequestTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentException("Request timeout must be positive", nameof(_options.RequestTimeout));
        }

        if (_options.StreamIdleTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentException("Stream idle timeout must be positive", nameof(_options.StreamIdleTimeout));
        }
    }

    private void ValidateSession(ChatSession session)
    {
        if (session == null)
            throw new ArgumentNullException(nameof(session));

        if (string.IsNullOrWhiteSpace(session.Model))
            throw new ArgumentException("Session model cannot be null or empty");

        if (string.IsNullOrWhiteSpace(session.ApiKey))
            throw new ArgumentException("Session has no API key");

        if (!session.Messages.Any())
            throw new ArgumentException("Session must contain at least one message");
    }

    private ChatCompletionRequestDto BuildRequestPayload(ChatSession session, ChatCompletionOptions options)
    {
        var messages = session.Messages.Select(m => new ChatMessageDto(m.Role, m.Content)).ToList();

        ResponseFormatDto? responseFormat = null;
        if (options.StructuredSchema != null)
        {
            responseFormat = new ResponseFormatDto(
                "json_schema",
                new JsonSchemaEnvelope(
                    options.StructuredSchema.Name,
                    true,
                    options.StructuredSchema.SchemaObject
                )
            );
        }

        return new ChatCompletionRequestDto(
            session.Model,
            messages,
            options.Stream ? true : null,
            options.Temperature,
            options.TopP,
            options.MaxTokens,
            options.PresencePenalty,
            options.FrequencyPenalty,
            options.Seed,
            responseFormat
        );
    }

    private async Task<HttpResponseMessage> SendRequestAsync(ChatCompletionRequestDto payload, string apiKey,
        CancellationToken cancellationToken, HttpCompletionOption completionOption = HttpCompletionOption.ResponseContentRead)
    {
        var json = JsonSerializer.Serialize(payload, _jsonOptions);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        var correlationId = Guid.NewGuid().ToString();
        content.Headers.Add("X-Correlation-Id", correlationId);

        Log.OpenRouterRequestSent(_logger, correlationId);

        using var request = new HttpRequestMessage(HttpMethod.Post, "chat/completions") { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

        var response = await _httpClient.SendAsync(request, completionOption, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            using (response)
            {
                await HandleErrorResponseAsync(response, correlationId);
            }
        }

        return response;
    }

    private async Task<T> DeserializeResponseAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var responseContent = await response.Content.ReadAsStringAsync(cancellationToken);
        
        try
        {
            var result = JsonSerializer.Deserialize<T>(responseContent, _jsonOptions);
            if (result == null)
            {
                throw new OpenRouterFatalException("Received null response from OpenRouter API");
            }
            return result;
        }
        catch (JsonException ex)
        {
            // The body is the AI model's answer, and a JsonException's message quotes it: the body's length and where
            // reading stopped go on, never its text, the message or the exception (change add-log-export, design D7).
            Log.OpenRouterResponseUnreadable(_logger, typeof(T).Name, responseContent.Length, ex.Path, ex.LineNumber,
                ex.BytePositionInLine);
            throw new OpenRouterFatalException(
                $"Failed to parse OpenRouter API response at {ex.Path ?? "$"} (line {ex.LineNumber}, byte {ex.BytePositionInLine})");
        }
    }

    /// <summary>
    /// Turns an error answer into its exception. Neither the log nor the exception message carries the error body:
    /// it can quote the prompt, for example in a moderation refusal, and the exceptions are logged by their callers.
    /// Only the status code and OpenRouter's error code go on (change add-log-export, design D7).
    /// </summary>
    private async Task HandleErrorResponseAsync(HttpResponseMessage response, string correlationId)
    {
        var errorCode = ReadErrorCode(await response.Content.ReadAsStringAsync());
        var statusCode = (int)response.StatusCode;
        var described = errorCode is null ? $"HTTP {statusCode}" : $"HTTP {statusCode}, error code {errorCode}";

        Log.OpenRouterCallRefused(_logger, statusCode, errorCode, correlationId);

        switch (response.StatusCode)
        {
            case System.Net.HttpStatusCode.Unauthorized:
                throw new OpenRouterAuthException($"Authentication failed ({described})", correlationId);

            case System.Net.HttpStatusCode.PaymentRequired:
                throw new OpenRouterInsufficientCreditsException($"Insufficient credits ({described})", correlationId);

            case System.Net.HttpStatusCode.Forbidden:
                throw new OpenRouterForbiddenException($"Forbidden ({described})", correlationId);

            case System.Net.HttpStatusCode.NotFound:
                throw new OpenRouterModelNotFoundException($"Model not found ({described})", requestId: correlationId);

            case System.Net.HttpStatusCode.TooManyRequests:
                var retryAfter = response.Headers.RetryAfter?.Delta;
                throw new OpenRouterRateLimitException($"Rate limit exceeded ({described})", retryAfter, correlationId);

            case System.Net.HttpStatusCode.BadRequest:
                throw new OpenRouterFatalException($"Bad request ({described})", requestId: correlationId);

            case System.Net.HttpStatusCode.InternalServerError:
            case System.Net.HttpStatusCode.BadGateway:
            case System.Net.HttpStatusCode.ServiceUnavailable:
            case System.Net.HttpStatusCode.GatewayTimeout:
                throw new OpenRouterTransientException($"Server error ({described})", requestId: correlationId);

            default:
                throw new OpenRouterFatalException($"Unexpected error ({described})", requestId: correlationId);
        }
    }

    /// <summary>
    /// OpenRouter's <c>error.code</c>, a number or a short string, from an error body such as
    /// <c>{"error":{"code":429,"message":"..."}}</c>; null when the body has none. The message is never read.
    /// </summary>
    private static string? ReadErrorCode(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("error", out var error)
                && error.ValueKind == JsonValueKind.Object)
            {
                return ReadErrorCode(error);
            }
        }
        catch (JsonException)
        {
            // Not JSON: no code to report.
        }
        return null;
    }

    /// <summary>The <c>code</c> of an OpenRouter error object, a number or a short string; its message is never read.</summary>
    private static string? ReadErrorCode(JsonElement error)
    {
        if (!error.TryGetProperty("code", out var code))
        {
            return null;
        }

        return code.ValueKind switch
        {
            JsonValueKind.Number => code.GetRawText(),
            // A short code such as "rate_limited"; anything long could be text, so it is left out.
            JsonValueKind.String when code.GetString() is { Length: <= 64 } text
                                      && text.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.') => text,
            _ => null,
        };
    }

    private static ChatCompletionResult MapToCompletionResult(ChatCompletionResponseDto response, TimeSpan duration)
    {
        var firstChoice = response.Choices.FirstOrDefault();
        if (firstChoice == null)
        {
            throw new OpenRouterFatalException("No choices returned in response");
        }

        var content = firstChoice.Message.Content?.ToString() ?? string.Empty;
        var usage = response.Usage != null 
            ? new TokenUsage
            {
                PromptTokens = response.Usage.PromptTokens,
                CompletionTokens = response.Usage.CompletionTokens,
                TotalTokens = response.Usage.TotalTokens
            }
            : new TokenUsage();

        return new ChatCompletionResult
        {
            Content = content,
            Model = response.Model,
            Usage = usage,
            RequestId = response.Id,
            FinishReason = firstChoice.FinishReason,
            Duration = duration,
            Cost = 0 // TODO: Calculate cost based on model pricing
        };
    }

    /// <summary>
    /// Log events of OpenRouter calls (4000 range; change add-log-export, design D5 and D7; the catalog of change
    /// add-application-logging, design D7). Never the prompt, the answer, an error body or the key.
    /// </summary>
    private static partial class Log
    {
        [LoggerMessage(EventId = 4012, Level = LogLevel.Warning,
            Message = "OpenRouter refused a call with HTTP {StatusCode} (error code {ErrorCode}, correlation {CorrelationId})")]
        public static partial void OpenRouterCallRefused(ILogger logger, int statusCode, string? errorCode,
            string correlationId);

        [LoggerMessage(EventId = 4014, Level = LogLevel.Error,
            Message = "OpenRouter answered with a {ResponseType} body of {Length} characters that could not be read at {JsonPath} (line {LineNumber}, byte {BytePosition})")]
        public static partial void OpenRouterResponseUnreadable(ILogger logger, string responseType, int length,
            string? jsonPath, long? lineNumber, long? bytePosition);

        [LoggerMessage(EventId = 4018, Level = LogLevel.Error,
            Message = "OpenRouter's answer does not match the schema {SchemaName} at {JsonPath} (line {LineNumber}, byte {BytePosition})")]
        public static partial void OpenRouterAnswerDoesNotMatchSchema(ILogger logger, string schemaName,
            string? jsonPath, long? lineNumber, long? bytePosition);

        [LoggerMessage(EventId = 4015, Level = LogLevel.Debug,
            Message = "An OpenRouter call was cancelled by its caller after {ElapsedMs} ms")]
        public static partial void OpenRouterCallCancelled(ILogger logger, long elapsedMs);

        [LoggerMessage(EventId = 4011, Level = LogLevel.Information,
            Message = "OpenRouter completed a call to {Model} in {ElapsedMs} ms: {PromptTokens} prompt, {CompletionTokens} completion, {TotalTokens} total tokens ({FinishReason})")]
        public static partial void OpenRouterCompletionCompleted(ILogger logger, string model, long elapsedMs,
            int promptTokens, int completionTokens, int totalTokens, string? finishReason);

        [LoggerMessage(EventId = 4013, Level = LogLevel.Error, Message = "An OpenRouter call failed after {ElapsedMs} ms")]
        public static partial void OpenRouterCallFailed(ILogger logger, Exception exception, long elapsedMs);

        [LoggerMessage(EventId = 4016, Level = LogLevel.Warning,
            Message = "An OpenRouter key check gave no answer about the key: {Reason} (HTTP {StatusCode})")]
        public static partial void OpenRouterKeyCheckFailed(ILogger logger, KeyCheckFailure reason, int? statusCode);

        [LoggerMessage(EventId = 4017, Level = LogLevel.Debug, Message = "OpenRouter answered a key check with HTTP {StatusCode}")]
        public static partial void OpenRouterKeyCheckAnswered(ILogger logger, int statusCode);

        [LoggerMessage(EventId = 4019, Level = LogLevel.Debug, Message = "Starting an OpenRouter call to {Model}")]
        public static partial void OpenRouterCompletionStarted(ILogger logger, string model);

        [LoggerMessage(EventId = 4020, Level = LogLevel.Debug, Message = "System message set for session {SessionId}")]
        public static partial void SystemMessageSet(ILogger logger, string sessionId);

        [LoggerMessage(EventId = 4021, Level = LogLevel.Debug, Message = "User message added to session {SessionId}")]
        public static partial void UserMessageAdded(ILogger logger, string sessionId);

        [LoggerMessage(EventId = 4022, Level = LogLevel.Debug, Message = "Assistant message added to session {SessionId}")]
        public static partial void AssistantMessageAdded(ILogger logger, string sessionId);

        [LoggerMessage(EventId = 4023, Level = LogLevel.Debug, Message = "Sending an OpenRouter request with correlation id {CorrelationId}")]
        public static partial void OpenRouterRequestSent(ILogger logger, string correlationId);

        /// <summary>
        /// An error inside a streamed answer, after its HTTP status was already 200: only OpenRouter's error code, never
        /// its message or the answer (change refresh-generate-page-with-live-progress, design D8).
        /// </summary>
        [LoggerMessage(EventId = 4029, Level = LogLevel.Warning,
            Message = "OpenRouter reported an error inside a streamed answer after {ElapsedMs} ms (error code {ErrorCode})")]
        public static partial void OpenRouterStreamErrorReported(ILogger logger, string? errorCode, long elapsedMs);
    }

    /// <summary>Why a key check gave no answer about the key; the names are part of the event (design D2).</summary>
    private enum KeyCheckFailure { Timeout, Unreachable, UnexpectedStatus, UnreadableBody, NoKeyDetails }
}
