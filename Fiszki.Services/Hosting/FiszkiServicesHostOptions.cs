namespace Fiszki.Services.Hosting;

/// <summary>
/// What the host tells the services about how it runs. The website passes its own values; the MCP server
/// passes the defaults, because it never generates flashcards or stores OpenRouter keys (design D6).
/// </summary>
/// <param name="IsTestMode">The website's test mode: the Test environment, the <c>TestMode</c> setting or
/// the <c>--test-mode</c> argument. Only then may the fake AI model be used.</param>
/// <param name="IsDevelopment">The Development environment. With test mode, it allows a temporary encryption
/// key for user keys when none is configured.</param>
public sealed record FiszkiServicesHostOptions(bool IsTestMode = false, bool IsDevelopment = false);
