namespace Fiszki.Components.Pages.OAuth;

/// <summary>
/// The consent page's log events, in a code-behind file because the logging source generator does not see the code
/// Razor generates (change add-application-logging, design D7; 5000 range).
/// </summary>
public partial class Consent
{
    private enum ConsentPageRefusal { InvalidLink, SignInExpired, UnknownClient }

    /// <summary>The client id only when it names a known kind of client; never the return address or its values.</summary>
    private void LogRefused(ConsentPageRefusal reason, string? clientId) => Log.ConsentPageRefused(Logger, reason, clientId);

    private static partial class Log
    {
        [LoggerMessage(EventId = 5012, Level = LogLevel.Information,
            Message = "The consent page could not be shown: {Reason} (client {ClientId})")]
        public static partial void ConsentPageRefused(ILogger logger, ConsentPageRefusal reason, string? clientId);
    }
}
