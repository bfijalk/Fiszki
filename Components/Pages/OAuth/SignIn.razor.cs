namespace Fiszki.Components.Pages.OAuth;

/// <summary>
/// The OAuth sign-in page's log event, in a code-behind file because the logging source generator does not see the
/// code Razor generates (change add-application-logging, design D7; 5000 range). The sign-in itself is logged by the
/// user service.
/// </summary>
public partial class SignIn
{
    /// <summary>A form posted with a return address that is not an OAuth request on this site: possibly an attack.</summary>
    private void LogReturnUrlRefused() => Log.OAuthReturnUrlRefused(Logger);

    private static partial class Log
    {
        [LoggerMessage(EventId = 5013, Level = LogLevel.Warning,
            Message = "A sign-in was refused because its return address is not an OAuth request of this site")]
        public static partial void OAuthReturnUrlRefused(ILogger logger);
    }
}
