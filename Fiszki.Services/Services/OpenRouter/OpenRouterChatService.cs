using System.Net.Http.Headers;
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
public class OpenRouterChatService : IOpenRouterChatService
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
            _logger.LogInformation("Starting OpenRouter completion for model {Model}", session.Model);

            var response = await SendRequestAsync(requestPayload, session.ApiKey, cancellationToken);
            var responseDto = await DeserializeResponseAsync<ChatCompletionResponseDto>(response, cancellationToken);

            var duration = DateTime.UtcNow - startTime;
            var result = MapToCompletionResult(responseDto, duration);

            _logger.LogInformation("OpenRouter completion completed in {Duration}ms. Tokens: {Tokens}", 
                duration.TotalMilliseconds, result.Usage.TotalTokens);

            return result;
        }
        catch (Exception ex) when (!(ex is OpenRouterException))
        {
            var duration = DateTime.UtcNow - startTime;
            _logger.LogError(ex, "OpenRouter completion failed after {Duration}ms", duration.TotalMilliseconds);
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
            _logger.LogError(ex, "Failed to deserialize structured response for schema {SchemaName}", schema.Name);
            throw new OpenRouterSchemaValidationException(
                $"Failed to deserialize response according to schema '{schema.Name}'", 
                new[] { ex.Message },
                baseResult.RequestId);
        }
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
                    _logger.LogInformation("OpenRouter refused an API key as unauthorized during a key check");
                    return new KeyCheckResult(KeyCheckOutcome.Unauthorized);
                case System.Net.HttpStatusCode.PaymentRequired:
                    _logger.LogInformation("OpenRouter answered a key check with payment required");
                    return new KeyCheckResult(KeyCheckOutcome.PaymentRequired);
                default:
                    _logger.LogWarning("OpenRouter answered a key check with HTTP {StatusCode}", (int)response.StatusCode);
                    return KeyCheckResult.Unknown;
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("OpenRouter did not answer a key check within {Timeout}", KeyCheckTimeout);
            return KeyCheckResult.Unknown;
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning("OpenRouter could not be reached for a key check: {Error}", ex.Message);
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
                _logger.LogWarning("OpenRouter answered a key check without key details");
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
            _logger.LogWarning("OpenRouter answered a key check with a body that could not be read");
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
        _logger.LogDebug("System message set for session {SessionId}", session.SessionId);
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

        _logger.LogDebug("User message added to session {SessionId}", session.SessionId);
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

        _logger.LogDebug("Assistant message added to session {SessionId}", session.SessionId);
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

    private async Task<HttpResponseMessage> SendRequestAsync(ChatCompletionRequestDto payload, string apiKey, CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(payload, _jsonOptions);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        var correlationId = Guid.NewGuid().ToString();
        content.Headers.Add("X-Correlation-Id", correlationId);

        _logger.LogDebug("Sending OpenRouter request with correlation ID {CorrelationId}", correlationId);

        using var request = new HttpRequestMessage(HttpMethod.Post, "chat/completions") { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

        var response = await _httpClient.SendAsync(request, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            await HandleErrorResponseAsync(response, correlationId);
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
            _logger.LogError(ex, "Failed to deserialize OpenRouter response: {Response}", responseContent);
            throw new OpenRouterFatalException("Failed to parse OpenRouter API response", ex);
        }
    }

    private async Task HandleErrorResponseAsync(HttpResponseMessage response, string correlationId)
    {
        var errorContent = await response.Content.ReadAsStringAsync();
        var statusCode = (int)response.StatusCode;

        _logger.LogError("OpenRouter API error {StatusCode}: {Error} (Correlation: {CorrelationId})", 
            statusCode, errorContent, correlationId);

        switch (response.StatusCode)
        {
            case System.Net.HttpStatusCode.Unauthorized:
                throw new OpenRouterAuthException($"Authentication failed: {errorContent}", correlationId);

            case System.Net.HttpStatusCode.PaymentRequired:
                throw new OpenRouterInsufficientCreditsException($"Insufficient credits: {errorContent}", correlationId);

            case System.Net.HttpStatusCode.Forbidden:
                throw new OpenRouterForbiddenException($"Forbidden: {errorContent}", correlationId);

            case System.Net.HttpStatusCode.NotFound:
                throw new OpenRouterModelNotFoundException($"Model not found: {errorContent}", requestId: correlationId);

            case System.Net.HttpStatusCode.TooManyRequests:
                var retryAfter = response.Headers.RetryAfter?.Delta;
                throw new OpenRouterRateLimitException($"Rate limit exceeded: {errorContent}", retryAfter, correlationId);

            case System.Net.HttpStatusCode.BadRequest:
                throw new OpenRouterFatalException($"Bad request: {errorContent}", requestId: correlationId);

            case System.Net.HttpStatusCode.InternalServerError:
            case System.Net.HttpStatusCode.BadGateway:
            case System.Net.HttpStatusCode.ServiceUnavailable:
            case System.Net.HttpStatusCode.GatewayTimeout:
                throw new OpenRouterTransientException($"Server error: {errorContent}", requestId: correlationId);

            default:
                throw new OpenRouterFatalException($"Unexpected error {statusCode}: {errorContent}", requestId: correlationId);
        }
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
}
