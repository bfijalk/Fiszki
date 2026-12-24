using System.IO.Pipelines;
using System.Net;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Fiszki.Services.Exceptions.OpenRouter;
using Fiszki.Services.Models.OpenRouter;
using Fiszki.Services.Services.OpenRouter;
using Fiszki.Tests.OAuth;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using Xunit;

namespace Fiszki.Tests.Services.OpenRouter;

/// <summary>
/// The streamed completion of the OpenRouter client against stubbed bodies in OpenRouter's documented format (change
/// refresh-generate-page-with-live-progress, design D1 and D8).
/// </summary>
public class OpenRouterChatServiceStreamTests
{
    private const string Marker = "tresc-odpowiedzi-3f9a51";

    private static string Part(string content, string? finishReason = null) =>
        "data: " + JsonSerializer.Serialize(new
        {
            id = "gen-1",
            @object = "chat.completion.chunk",
            model = "openai/gpt-4o-mini",
            choices = new[] { new { index = 0, delta = new { role = "assistant", content }, finish_reason = finishReason } }
        }) + "\n\n";

    private const string UsagePart =
        "data: {\"id\":\"gen-1\",\"object\":\"chat.completion.chunk\",\"choices\":[{\"index\":0,\"delta\":{\"content\":\"\"},\"finish_reason\":\"stop\"}],\"usage\":{\"prompt_tokens\":10,\"completion_tokens\":20,\"total_tokens\":30}}\n\n";

    private const string Done = "data: [DONE]\n\n";

    private static string ErrorPart(string code) =>
        "data: {\"id\":\"gen-1\",\"object\":\"chat.completion.chunk\",\"provider\":\"OpenAI\","
        + "\"error\":{\"code\":\"" + code + "\",\"message\":\"Provider failed while answering: " + Marker + "\"},"
        + "\"choices\":[{\"index\":0,\"delta\":{\"content\":\"\"},\"finish_reason\":\"error\"}]}\n\n";

    private static OpenRouterChatService Client(HttpMessageHandler handler, ILogger<OpenRouterChatService>? logger = null,
        TimeSpan? idleTimeout = null) =>
        new(
            new HttpClient(handler) { BaseAddress = new Uri("https://openrouter.test/api/v1/") },
            Options.Create(new OpenRouterOptions { StreamIdleTimeout = idleTimeout ?? TimeSpan.FromSeconds(30) }),
            logger ?? new FakeLogger<OpenRouterChatService>());

    private static StubHttpMessageHandler Serving(string body) =>
        new((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, "text/event-stream")
        }));

    private static ChatSession Session(OpenRouterChatService client)
    {
        var session = client.CreateSession("openai/gpt-4o-mini", "sk-or-v1-some-key");
        client.AddUserMessage(session, "Write flashcards");
        return session;
    }

    private static async Task<List<ChatStreamChunk>> ReadAll(OpenRouterChatService client, List<ChatStreamChunk>? into = null,
        CancellationToken ct = default)
    {
        var chunks = into ?? new List<ChatStreamChunk>();
        await foreach (var chunk in client.StreamAsync(Session(client), cancellationToken: ct))
        {
            chunks.Add(chunk);
        }
        return chunks;
    }

    /// <summary>A body written while the client reads it; records whether the response's content was disposed.</summary>
    private sealed class LiveBody
    {
        private readonly Pipe _pipe = new();

        public LiveBody() => Content = new TrackingContent(_pipe.Reader.AsStream());

        public TrackingContent Content { get; }

        public StubHttpMessageHandler Handler => new((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = Content }));

        public async Task WriteAsync(string text) => await _pipe.Writer.WriteAsync(Encoding.UTF8.GetBytes(text));

        public async Task EndAsync() => await _pipe.Writer.CompleteAsync();
    }

    private sealed class TrackingContent(Stream stream) : StreamContent(stream)
    {
        public bool Disposed { get; private set; }

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }

    // Task 1.1

    [Fact]
    public async Task Stream_SendsAStreamedRequest_AndReturnsEachPart_SkippingCommentsUntilDone()
    {
        string? requestBody = null;
        var handler = new StubHttpMessageHandler(async (request, _) =>
        {
            requestBody = await request.Content!.ReadAsStringAsync();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    ": OPENROUTER PROCESSING\n\n" + Part("Hel") + ": OPENROUTER PROCESSING\n\n" + Part("lo") + UsagePart + Done
                    + Part("after the end"),
                    Encoding.UTF8, "text/event-stream")
            };
        });
        var client = Client(handler);

        var chunks = await ReadAll(client);

        requestBody.Should().Contain("\"stream\":true");
        string.Concat(chunks.Select(c => c.TextDelta)).Should().Be("Hello", "the part after [DONE] is not read");
        chunks.Last().FinishReason.Should().Be("stop");
        chunks.Last().Usage.Should().BeEquivalentTo(new TokenUsage { PromptTokens = 10, CompletionTokens = 20, TotalTokens = 30 });
    }

    [Fact]
    public async Task Stream_LogsTheCompletion_WithTheUsageOfTheLastPart()
    {
        var logger = new FakeLogger<OpenRouterChatService>();
        var client = Client(Serving(Part("Hello") + UsagePart + Done), logger);

        await ReadAll(client);

        var completed = logger.Collector.GetSnapshot().Should()
            .ContainSingle(r => r.Id.Name == "OpenRouterCompletionCompleted").Subject;
        completed.Level.Should().Be(LogLevel.Information);
        completed.GetStructuredStateValue("TotalTokens").Should().Be("30");
        completed.GetStructuredStateValue("FinishReason").Should().Be("stop");
    }

    [Fact]
    public async Task Stream_AnErrorInsideTheAnswer_ThrowsWithItsCodeOnly_AfterThePartsBeforeIt()
    {
        var client = Client(Serving(Part("Hel") + ErrorPart("server_error") + Done));
        var chunks = new List<ChatStreamChunk>();

        var read = () => ReadAll(client, chunks);

        var thrown = await read.Should().ThrowAsync<OpenRouterStreamException>();
        thrown.Which.ErrorCode.Should().Be("server_error");
        thrown.Which.ToString().Should().NotContain(Marker);
        chunks.Select(c => c.TextDelta).Should().Equal("Hel");
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, typeof(OpenRouterAuthException))]
    [InlineData(HttpStatusCode.PaymentRequired, typeof(OpenRouterInsufficientCreditsException))]
    [InlineData(HttpStatusCode.TooManyRequests, typeof(OpenRouterRateLimitException))]
    public async Task Stream_ARefusalBeforeTheAnswer_KeepsItsException(HttpStatusCode status, Type expected)
    {
        var client = Client(new StubHttpMessageHandler((_, _) => Task.FromResult(
            OpenRouterChatServiceTests.Answer(status, "{\"error\":{\"code\":" + (int)status + ",\"message\":\"no\"}}"))));

        var read = () => ReadAll(client);

        (await read.Should().ThrowAsync<OpenRouterException>()).Which.Should().BeOfType(expected);
    }

    [Fact]
    public async Task Stream_CancelledByTheCaller_ClosesTheResponse()
    {
        var body = new LiveBody();
        var client = Client(body.Handler);
        using var cancel = new CancellationTokenSource();
        await body.WriteAsync(Part("first"));
        var chunks = new List<ChatStreamChunk>();

        var reading = Task.Run(async () =>
        {
            await foreach (var chunk in client.StreamAsync(Session(client), cancellationToken: cancel.Token))
            {
                chunks.Add(chunk);
                cancel.Cancel();
            }
        });

        await reading.Invoking(r => r).Should().ThrowAsync<OperationCanceledException>();
        chunks.Should().ContainSingle();
        body.Content.Disposed.Should().BeTrue("closing the response stops the model and its billing");
    }

    [Fact]
    public async Task Stream_StoppedByTheReader_ClosesTheResponse()
    {
        var body = new LiveBody();
        var client = Client(body.Handler);
        await body.WriteAsync(Part("first") + Part("second"));

        await foreach (var _ in client.StreamAsync(Session(client)))
        {
            break;
        }

        body.Content.Disposed.Should().BeTrue();
    }

    [Fact]
    public async Task Stream_EndingWithoutDone_IsABrokenAnswer()
    {
        var client = Client(Serving(Part("Hel")));

        var read = () => ReadAll(client);

        await read.Should().ThrowAsync<OpenRouterTransientException>().WithMessage("*ended before it was complete*");
    }

    [Fact]
    public async Task Stream_AnUnreadablePart_IsLoggedByItsLength_NeverItsText()
    {
        var logger = new FakeLogger<OpenRouterChatService>();
        var client = Client(Serving(Part("Hel") + "data: {\"choices\": [ not json " + Marker + "\n\n" + Done), logger);

        var read = () => ReadAll(client);

        var thrown = await read.Should().ThrowAsync<OpenRouterFatalException>();
        thrown.Which.ToString().Should().NotContain(Marker);
        logger.Collector.GetSnapshot().Should().Contain(r => r.Id.Name == "OpenRouterResponseUnreadable");
        logger.Collector.GetSnapshot().Should().NotContain(r => r.Message.Contains(Marker));
    }

    // Task 1.2

    [Fact]
    public async Task Stream_ThatStalls_EndsWithATimeout()
    {
        var body = new LiveBody();
        var client = Client(body.Handler, idleTimeout: TimeSpan.FromMilliseconds(200));
        await body.WriteAsync(Part("first"));

        var read = () => ReadAll(client);

        await read.Should().ThrowAsync<OpenRouterTransientException>().WithMessage("*stalled*");
        body.Content.Disposed.Should().BeTrue();
    }

    [Fact]
    public async Task Stream_OfKeepAliveCommentsOnly_EndsWithATimeout()
    {
        var body = new LiveBody();
        var client = Client(body.Handler, idleTimeout: TimeSpan.FromMilliseconds(300));
        using var stop = new CancellationTokenSource();
        var keepAlive = Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                await body.WriteAsync(": OPENROUTER PROCESSING\n\n");
                await Task.Delay(50);
            }
        });

        var read = () => ReadAll(client);

        await read.Should().ThrowAsync<OpenRouterTransientException>().WithMessage("*stalled*");
        stop.Cancel();
        await keepAlive;
    }

    [Fact]
    public async Task Stream_WithSlowButRegularParts_Completes()
    {
        var body = new LiveBody();
        var client = Client(body.Handler, idleTimeout: TimeSpan.FromMilliseconds(400));
        var writing = Task.Run(async () =>
        {
            foreach (var text in new[] { "a", "b", "c", "d", "e" })
            {
                await Task.Delay(150);
                await body.WriteAsync(Part(text));
            }
            await body.WriteAsync(UsagePart + Done);
            await body.EndAsync();
        });

        var chunks = await ReadAll(client);
        await writing;

        string.Concat(chunks.Select(c => c.TextDelta)).Should().Be("abcde", "five parts over 750 ms never leave a gap of 400 ms");
    }

    [Fact]
    public async Task Stream_ThatHasStarted_IsNotCutByTheRequestTimeout()
    {
        // HttpClient.Timeout (the client's RequestTimeout) bounds only the time until the answer starts: a long answer
        // that keeps arriving is bounded by the idle timeout instead (design D1).
        var body = new LiveBody();
        var client = new OpenRouterChatService(
            new HttpClient(body.Handler) { BaseAddress = new Uri("https://openrouter.test/api/v1/"), Timeout = TimeSpan.FromMilliseconds(300) },
            Options.Create(new OpenRouterOptions { StreamIdleTimeout = TimeSpan.FromSeconds(5) }),
            new FakeLogger<OpenRouterChatService>());
        var writing = Task.Run(async () =>
        {
            foreach (var text in new[] { "a", "b", "c", "d", "e", "f" })
            {
                await Task.Delay(150);
                await body.WriteAsync(Part(text));
            }
            await body.WriteAsync(UsagePart + Done);
            await body.EndAsync();
        });

        var chunks = await ReadAll(client);
        await writing;

        string.Concat(chunks.Select(c => c.TextDelta)).Should().Be("abcdef", "900 ms of answer outlast a request timeout of 300 ms");
    }

    // Task 1.3

    [Fact]
    public async Task Stream_AnErrorInsideTheAnswer_IsLoggedAsAWarning_WithTheCodeOnly()
    {
        var logger = new FakeLogger<OpenRouterChatService>();
        var client = Client(Serving(Part("Hel") + ErrorPart("server_error")), logger);

        var read = () => ReadAll(client);

        await read.Should().ThrowAsync<OpenRouterStreamException>();
        var reported = logger.Collector.GetSnapshot().Should()
            .ContainSingle(r => r.Id.Name == "OpenRouterStreamErrorReported").Subject;
        reported.Level.Should().Be(LogLevel.Warning);
        reported.Id.Id.Should().Be(4029);
        reported.GetStructuredStateValue("ErrorCode").Should().Be("server_error");
        logger.Collector.GetSnapshot().Should().NotContain(r => r.Message.Contains(Marker));
    }

    [Fact]
    public async Task Stream_NoLogRecord_ContainsTheTextOfTheAnswer()
    {
        var logger = new FakeLogger<OpenRouterChatService>();
        logger.ControlLevel(LogLevel.Trace, true);
        var client = Client(Serving(Part("{\"flashcards\":[{\"front\":\"" + Marker) + Part("\"}]}") + UsagePart + Done), logger);

        await ReadAll(client);

        logger.Collector.GetSnapshot().Should().NotBeEmpty();
        logger.Collector.GetSnapshot().Should().NotContain(r => r.Message.Contains(Marker));
        logger.Collector.GetSnapshot().Where(r => r.Level > LogLevel.Debug).Select(r => r.Id.Name)
            .Should().Equal("OpenRouterCompletionCompleted");
    }
}
