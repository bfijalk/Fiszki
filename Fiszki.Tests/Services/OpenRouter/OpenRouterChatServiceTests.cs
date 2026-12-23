using System.Net;
using System.Text;
using FluentAssertions;
using Fiszki.Services.Exceptions.OpenRouter;
using Fiszki.Services.Models.OpenRouter;
using Fiszki.Services.Services.OpenRouter;
using Fiszki.Tests.OAuth;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using Xunit;

namespace Fiszki.Tests.Services.OpenRouter;

/// <summary>
/// The OpenRouter client against stubbed HTTP answers (change add-account-panel-and-ai-availability, design D1).
/// </summary>
public class OpenRouterChatServiceTests
{
    private const string CompletionJson = """
        {"id":"gen-1","object":"chat.completion","created":1,"model":"openai/gpt-4o-mini",
         "choices":[{"index":0,"message":{"role":"assistant","content":"hello"},"finish_reason":"stop"}],
         "usage":{"prompt_tokens":1,"completion_tokens":1,"total_tokens":2}}
        """;

    internal static OpenRouterChatService CreateClient(HttpMessageHandler handler, string configuredKey = "") =>
        new(
            new HttpClient(handler) { BaseAddress = new Uri("https://openrouter.test/api/v1/") },
            Options.Create(new OpenRouterOptions { ApiKey = configuredKey }),
            NullLogger<OpenRouterChatService>.Instance);

    internal static HttpResponseMessage Answer(HttpStatusCode status, string body = "{}") =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static ChatSession SessionWith(OpenRouterChatService client, string apiKey)
    {
        var session = client.CreateSession("openai/gpt-4o-mini", apiKey);
        client.AddUserMessage(session, "Say hello");
        return session;
    }

    [Fact]
    public void Constructor_WithoutAnyConfiguredKey_DoesNotThrow()
    {
        var create = () => CreateClient(new StubHttpMessageHandler((_, _) => Task.FromResult(Answer(HttpStatusCode.OK))));

        create.Should().NotThrow("the Generate page must be creatable without a key");
    }

    [Fact]
    public async Task EachRequest_CarriesTheKeyOfItsOwnSession()
    {
        var seenKeys = new List<string?>();
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            seenKeys.Add(request.Headers.Authorization?.Scheme + " " + request.Headers.Authorization?.Parameter);
            return Task.FromResult(Answer(HttpStatusCode.OK, CompletionJson));
        });
        var client = CreateClient(handler, configuredKey: "application-key");

        await client.CompleteAsync(SessionWith(client, "user-key-one"));
        await client.CompleteAsync(SessionWith(client, "user-key-two"));

        seenKeys.Should().Equal("Bearer user-key-one", "Bearer user-key-two");
    }

    public static TheoryData<HttpStatusCode, Type> ErrorAnswers => new()
    {
        { HttpStatusCode.Unauthorized, typeof(OpenRouterAuthException) },
        { HttpStatusCode.PaymentRequired, typeof(OpenRouterInsufficientCreditsException) },
        { HttpStatusCode.Forbidden, typeof(OpenRouterForbiddenException) },
        { HttpStatusCode.TooManyRequests, typeof(OpenRouterRateLimitException) },
        { HttpStatusCode.ServiceUnavailable, typeof(OpenRouterTransientException) },
    };

    [Theory]
    [MemberData(nameof(ErrorAnswers))]
    public async Task ErrorAnswers_BecomeTheirOwnExceptions(HttpStatusCode status, Type expected)
    {
        var client = CreateClient(new StubHttpMessageHandler((_, _) =>
            Task.FromResult(Answer(status, """{"error":{"code":0,"message":"refused"}}"""))));

        var complete = () => client.CompleteAsync(SessionWith(client, "some-key"));

        (await complete.Should().ThrowAsync<OpenRouterException>()).Which.Should().BeOfType(expected);
    }

    [Fact]
    public async Task Forbidden_IsNotAnAuthenticationFailure()
    {
        var client = CreateClient(new StubHttpMessageHandler((_, _) => Task.FromResult(Answer(HttpStatusCode.Forbidden))));

        var complete = () => client.CompleteAsync(SessionWith(client, "some-key"));

        (await complete.Should().ThrowAsync<OpenRouterException>()).Which.Should().NotBeOfType<OpenRouterAuthException>(
            "a moderation block of one text must not mark the key as rejected (design D2)");
    }

    [Fact]
    public async Task CheckKey_AskTheKeyEndpointWithTheGivenKey()
    {
        HttpRequestMessage? seen = null;
        var client = CreateClient(new StubHttpMessageHandler((request, _) =>
        {
            seen = request;
            return Task.FromResult(Answer(HttpStatusCode.OK, """{"data":{"limit_remaining":null,"expires_at":null}}"""));
        }));

        await client.CheckKeyAsync("checked-key");

        seen!.Method.Should().Be(HttpMethod.Get);
        seen.RequestUri!.ToString().Should().Be("https://openrouter.test/api/v1/key");
        seen.Headers.Authorization!.ToString().Should().Be("Bearer checked-key");
    }

    [Fact]
    public async Task CheckKey_Accepted_ReturnsLimitAndExpiry()
    {
        var client = CreateClient(new StubHttpMessageHandler((_, _) => Task.FromResult(Answer(HttpStatusCode.OK,
            """{"data":{"label":"k","limit":10,"limit_remaining":2.5,"expires_at":"2027-01-31T12:00:00Z","usage":7.5}}"""))));

        var result = await client.CheckKeyAsync("some-key");

        result.Should().Be(new KeyCheckResult(KeyCheckOutcome.Accepted, 2.5m,
            new DateTimeOffset(2027, 1, 31, 12, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public async Task CheckKey_AcceptedWithoutLimitOrExpiry_HasNeither()
    {
        var client = CreateClient(new StubHttpMessageHandler((_, _) => Task.FromResult(Answer(HttpStatusCode.OK,
            """{"data":{"limit":null,"limit_remaining":null,"expires_at":null}}"""))));

        var result = await client.CheckKeyAsync("some-key");

        result.Should().Be(new KeyCheckResult(KeyCheckOutcome.Accepted));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, KeyCheckOutcome.Unauthorized)]
    [InlineData(HttpStatusCode.PaymentRequired, KeyCheckOutcome.PaymentRequired)]
    [InlineData(HttpStatusCode.InternalServerError, KeyCheckOutcome.Unknown)]
    [InlineData(HttpStatusCode.Forbidden, KeyCheckOutcome.Unknown)]
    public async Task CheckKey_RefusalsAndOtherAnswers(HttpStatusCode status, KeyCheckOutcome expected)
    {
        var client = CreateClient(new StubHttpMessageHandler((_, _) => Task.FromResult(Answer(status))));

        var result = await client.CheckKeyAsync("some-key");

        result.Outcome.Should().Be(expected);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"error":"no data"}""")]
    public async Task CheckKey_UnreadableBody_IsUnknown(string body)
    {
        var client = CreateClient(new StubHttpMessageHandler((_, _) => Task.FromResult(Answer(HttpStatusCode.OK, body))));

        var result = await client.CheckKeyAsync("some-key");

        result.Outcome.Should().Be(KeyCheckOutcome.Unknown);
    }

    [Fact]
    public async Task CheckKey_NoAnswerInTime_IsUnknown()
    {
        var client = new OpenRouterChatService(
            new HttpClient(new StubHttpMessageHandler(async (_, cancellationToken) =>
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return Answer(HttpStatusCode.OK);
            })) { BaseAddress = new Uri("https://openrouter.test/api/v1/") },
            Options.Create(new OpenRouterOptions()),
            NullLogger<OpenRouterChatService>.Instance)
        {
            KeyCheckTimeout = TimeSpan.FromMilliseconds(50)
        };

        var result = await client.CheckKeyAsync("some-key");

        result.Outcome.Should().Be(KeyCheckOutcome.Unknown);
    }

    [Fact]
    public async Task CheckKey_NetworkError_IsUnknown()
    {
        var client = CreateClient(new StubHttpMessageHandler((_, _) =>
            throw new HttpRequestException("No such host is known.")));

        var result = await client.CheckKeyAsync("some-key");

        result.Outcome.Should().Be(KeyCheckOutcome.Unknown);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.PaymentRequired)]
    [InlineData(HttpStatusCode.BadGateway)]
    public async Task NoLogEntry_ContainsTheKey(HttpStatusCode status)
    {
        const string key = "sk-or-v1-distinctive-secret-0123456789";
        var logger = new ListLogger<OpenRouterChatService>();
        var client = new OpenRouterChatService(
            new HttpClient(new StubHttpMessageHandler((_, _) =>
                Task.FromResult(Answer(status, status == HttpStatusCode.OK ? CompletionJson : "{}"))))
            { BaseAddress = new Uri("https://openrouter.test/api/v1/") },
            Options.Create(new OpenRouterOptions()),
            logger);

        await client.CheckKeyAsync(key);
        try
        {
            await client.CompleteAsync(SessionWith(client, key));
        }
        catch (OpenRouterException)
        {
            // Refusals are expected; only the log matters here.
        }

        logger.Messages.Should().NotBeEmpty();
        string.Join("\n", logger.Messages).Should().NotContain(key, "spec ai-generation-availability: OpenRouter keys are not disclosed");
    }

    // Spec observability, "No credentials or user content in logs", scenario "Unreadable answer from OpenRouter"
    // (change add-log-export, design D7).

    private const string Marker = "tresc-uzytkownika-6b1d04";

    private static OpenRouterChatService ClientWith(FakeLogger<OpenRouterChatService> logger, HttpStatusCode status, string body) =>
        new(
            new HttpClient(new StubHttpMessageHandler((_, _) => Task.FromResult(Answer(status, body))))
            { BaseAddress = new Uri("https://openrouter.test/api/v1/") },
            Options.Create(new OpenRouterOptions()),
            logger);

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "401")]
    [InlineData(HttpStatusCode.PaymentRequired, "402")]
    [InlineData(HttpStatusCode.Forbidden, "403")]
    [InlineData(HttpStatusCode.TooManyRequests, "429")]
    [InlineData(HttpStatusCode.BadGateway, "502")]
    public async Task AnErrorBody_IsInNoLogAndNoExceptionMessage_OnlyItsStatusAndErrorCode(HttpStatusCode status, string code)
    {
        var logger = new FakeLogger<OpenRouterChatService>();
        var body = "{\"error\":{\"code\":" + code + ",\"message\":\"Your input was flagged: " + Marker
                   + "\",\"metadata\":{\"flagged_input\":\"" + Marker + "\"}}}";
        var client = ClientWith(logger, status, body);

        var call = () => client.CompleteAsync(SessionWith(client, "sk-or-v1-some-key"));

        var thrown = await call.Should().ThrowAsync<OpenRouterException>();
        thrown.Which.ToString().Should().NotContain(Marker).And.Contain($"HTTP {(int)status}");
        var refused = logger.Collector.GetSnapshot().Should().ContainSingle(r => r.Id.Name == "OpenRouterCallRefused").Subject;
        refused.Level.Should().Be(LogLevel.Warning);
        refused.GetStructuredStateValue("StatusCode").Should().Be(((int)status).ToString());
        refused.GetStructuredStateValue("ErrorCode").Should().Be(code);
        logger.Collector.GetSnapshot().Should().NotContain(r => r.Message.Contains(Marker));
    }

    [Fact]
    public async Task AnUnreadableAnswer_IsLoggedByItsLength_NeverItsText()
    {
        var logger = new FakeLogger<OpenRouterChatService>();
        var body = "{\"choices\": [ this is not JSON " + Marker;
        var client = ClientWith(logger, HttpStatusCode.OK, body);

        var call = () => client.CompleteAsync(SessionWith(client, "sk-or-v1-some-key"));

        var thrown = await call.Should().ThrowAsync<OpenRouterException>();
        thrown.Which.ToString().Should().NotContain(Marker, "a JsonException's message quotes the input, so it is not passed on");
        var unreadable = logger.Collector.GetSnapshot().Should().ContainSingle(r => r.Id.Name == "OpenRouterResponseUnreadable").Subject;
        unreadable.Level.Should().Be(LogLevel.Error);
        unreadable.GetStructuredStateValue("Length").Should().Be(body.Length.ToString());
        unreadable.GetStructuredStateValue("JsonPath").Should().StartWith("$.choices");
        logger.Collector.GetSnapshot().Should().NotContain(r => r.Message.Contains(Marker)
                                                                 || (r.Exception != null && r.Exception.ToString().Contains(Marker)));
    }

    private sealed record Cards(IReadOnlyList<string> Flashcards);

    [Fact]
    public async Task AnAnswerThatDoesNotMatchTheSchema_IsLoggedByWhereReadingStopped_NeverItsText()
    {
        var logger = new FakeLogger<OpenRouterChatService>();
        // A completion whose content is the model's answer, with a flashcard text where a list is expected.
        var content = "{\\\"flashcards\\\": \\\"" + Marker + "\\\"}";
        var body = CompletionJson.Replace("\"content\":\"hello\"", "\"content\":\"" + content + "\"");
        var client = ClientWith(logger, HttpStatusCode.OK, body);
        var schema = new JsonSchemaDescriptor { Name = "flashcards", SchemaObject = new { type = "object" } };

        var call = () => client.CompleteStructuredAsync<Cards>(SessionWith(client, "sk-or-v1-some-key"), schema);

        var thrown = await call.Should().ThrowAsync<OpenRouterSchemaValidationException>();
        thrown.Which.ToString().Should().NotContain(Marker);
        string.Join(" ", thrown.Which.ValidationErrors).Should().NotContain(Marker);
        var mismatch = logger.Collector.GetSnapshot().Should().ContainSingle(r => r.Id.Name == "OpenRouterAnswerDoesNotMatchSchema").Subject;
        mismatch.GetStructuredStateValue("SchemaName").Should().Be("flashcards");
        logger.Collector.GetSnapshot().Should().NotContain(r => r.Message.Contains(Marker)
                                                                 || (r.Exception != null && r.Exception.ToString().Contains(Marker)));
    }

    [Fact]
    public async Task ACancelledCall_IsNotLoggedAsAnError_AndStaysACancellation()
    {
        var logger = new FakeLogger<OpenRouterChatService>();
        var client = new OpenRouterChatService(
            new HttpClient(new StubHttpMessageHandler(async (_, cancellationToken) =>
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return Answer(HttpStatusCode.OK, CompletionJson);
            })) { BaseAddress = new Uri("https://openrouter.test/api/v1/") },
            Options.Create(new OpenRouterOptions()),
            logger);
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        var call = () => client.CompleteAsync(SessionWith(client, "sk-or-v1-some-key"), cancellationToken: cancel.Token);

        await call.Should().ThrowAsync<OperationCanceledException>();
        logger.Collector.GetSnapshot().Should().NotContain(r => r.Level >= LogLevel.Error);
        logger.Collector.GetSnapshot().Should().Contain(r => r.Id.Name == "OpenRouterCallCancelled");
    }

    // Spec observability, "Calls to OpenRouter are logged" (change add-application-logging, task 4.2).

    [Fact]
    public async Task ACompletedCall_IsLoggedWithModelDurationAndTokens_NeverThePromptOrAnswer()
    {
        var logger = new FakeLogger<OpenRouterChatService>();
        var client = ClientWith(logger, HttpStatusCode.OK, CompletionJson);

        await client.CompleteAsync(SessionWith(client, "sk-or-v1-some-key"));

        var completed = logger.Collector.GetSnapshot().Should().ContainSingle(r => r.Id.Name == "OpenRouterCompletionCompleted").Subject;
        completed.Level.Should().Be(LogLevel.Information);
        completed.GetStructuredStateValue("Model").Should().Be("openai/gpt-4o-mini");
        completed.GetStructuredStateValue("PromptTokens").Should().Be("1");
        completed.GetStructuredStateValue("CompletionTokens").Should().Be("1");
        completed.GetStructuredStateValue("TotalTokens").Should().Be("2");
        completed.GetStructuredStateValue("FinishReason").Should().Be("stop");
        logger.Collector.GetSnapshot().Where(r => r.Level >= LogLevel.Information).Select(r => r.Id.Name)
            .Should().Equal("OpenRouterCompletionCompleted");
        logger.Collector.GetSnapshot().Should().NotContain(r => r.Message.Contains("Say hello") || r.Message.Contains("hello\""));
    }

    [Fact]
    public async Task AKeyCheckWithoutAnAnswer_IsAWarningWithItsReason()
    {
        var logger = new FakeLogger<OpenRouterChatService>();
        var client = new OpenRouterChatService(
            new HttpClient(new StubHttpMessageHandler(async (_, cancellationToken) =>
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return Answer(HttpStatusCode.OK);
            })) { BaseAddress = new Uri("https://openrouter.test/api/v1/") },
            Options.Create(new OpenRouterOptions()),
            logger)
        {
            KeyCheckTimeout = TimeSpan.FromMilliseconds(50)
        };

        await client.CheckKeyAsync("sk-or-v1-checked-key");

        var failed = logger.Collector.GetSnapshot().Should().ContainSingle(r => r.Id.Name == "OpenRouterKeyCheckFailed").Subject;
        failed.Level.Should().Be(LogLevel.Warning);
        failed.GetStructuredStateValue("Reason").Should().Be("Timeout");
        logger.Collector.GetSnapshot().Should().NotContain(r => r.Message.Contains("sk-or-v1-checked-key"));
    }

    [Fact]
    public async Task AKeyCheckAnsweredUnauthorized_IsOnlyDebug_TheCallerLogsTheOutcome()
    {
        var logger = new FakeLogger<OpenRouterChatService>();
        var client = ClientWith(logger, HttpStatusCode.Unauthorized, "{}");

        await client.CheckKeyAsync("sk-or-v1-checked-key");

        logger.Collector.GetSnapshot().Should().ContainSingle()
            .Which.Should().Match<FakeLogRecord>(r => r.Id.Name == "OpenRouterKeyCheckAnswered" && r.Level == LogLevel.Debug);
    }

    [Fact]
    public void CreateSession_WithoutAKey_IsRefused()
    {
        var client = CreateClient(new StubHttpMessageHandler((_, _) => Task.FromResult(Answer(HttpStatusCode.OK))));

        var create = () => client.CreateSession("openai/gpt-4o-mini", " ");

        create.Should().Throw<ArgumentException>();
    }
}
